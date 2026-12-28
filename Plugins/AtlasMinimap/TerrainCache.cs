// <copyright file="TerrainCache.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace AtlasMinimap;

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

// Only stable grid coordinates and terrain IDs belong on disk. Player markers,
// view geometry and UI objects always come from the current Atlas.
internal sealed class TerrainCache(string directory)
{
    private const int RecordSize = 9;
    private const int MaxCells = 2_000_000;
    private const int DigestSize = 32;
    private const int HeaderSize = 8;
    private const uint Format = 0x314d5441; // ATM1
    private int saved;
    private long nextWrite;
    private string? file;
    private bool unreadable;
    public string Character { get; private set; } = string.Empty;
    public bool Failed { get; private set; }
    public int SavedCount { get; private set; }

    public void Switch(Overview map, string character)
    {
        if (this.Character == character) return;
        this.Save(map);
        map.Reset();
        this.Character = character;
        this.file = null;
        this.nextWrite = 0;
        this.Failed = this.unreadable = false;
        this.SavedCount = 0;
        if (character.Length > 0)
        {
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character)));
            this.file = Path.Combine(directory, id + ".atlas");
            this.Load(map);
        }

        this.saved = map.TerrainRevision;
    }

    private void Load(Overview map)
    {
        try
        {
            using var input = File.OpenRead(this.file!);
            if (input.Length < HeaderSize + DigestSize || input.Length > HeaderSize + DigestSize + RecordSize * MaxCells)
                throw new InvalidDataException();
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            var payload = bytes.AsSpan(0, bytes.Length - DigestSize);
            var count = BinaryPrimitives.ReadInt32LittleEndian(payload[4..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(payload) != Format || count is < 0 or > MaxCells ||
                payload.Length != HeaderSize + RecordSize * count ||
                !SHA256.HashData(payload).AsSpan().SequenceEqual(bytes.AsSpan(payload.Length)))
                throw new InvalidDataException();

            for (var i = 0; i < count; i++)
            {
                var record = payload[(HeaderSize + i * RecordSize)..];
                var key = new GridKey(BinaryPrimitives.ReadInt32LittleEndian(record),
                    BinaryPrimitives.ReadInt32LittleEndian(record[4..]));
                map.Add(key, record[8], record[8] == Overview.Mist);
            }

            this.SavedCount = map.Terrain.Count;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // First run for this character.
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Never overwrite a cache that could not be verified.
            this.Failed = this.unreadable = true;
        }
    }

    public void Checkpoint(Overview map, long now)
    {
        if (now < this.nextWrite || map.TerrainRevision == this.saved) return;
        this.nextWrite = now + 5000;
        this.Save(map);
    }

    public void Save(Overview map)
    {
        if (this.file == null || this.unreadable || map.TerrainRevision == this.saved || map.Terrain.Count == 0) return;
        var tmp = this.file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (map.Terrain.Count > MaxCells) throw new InvalidDataException();
            var bytes = new byte[HeaderSize + map.Terrain.Count * RecordSize + DigestSize];
            var payload = bytes.AsSpan(0, bytes.Length - DigestSize);
            BinaryPrimitives.WriteUInt32LittleEndian(payload, Format);
            BinaryPrimitives.WriteInt32LittleEndian(payload[4..], map.Terrain.Count);
            var offset = HeaderSize;
            foreach (var (grid, id) in map.Terrain)
            {
                BinaryPrimitives.WriteInt32LittleEndian(payload[offset..], grid.X);
                BinaryPrimitives.WriteInt32LittleEndian(payload[(offset + 4)..], grid.Y);
                payload[offset + 8] = id;
                offset += RecordSize;
            }

            SHA256.HashData(payload, bytes.AsSpan(payload.Length));
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, this.file, overwrite: true);
            this.saved = map.TerrainRevision;
            this.SavedCount = map.Terrain.Count;
            this.Failed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            this.Failed = true;
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }

    public bool ClearCurrent(Overview map)
    {
        if (this.file == null) return false;
        try
        {
            File.Delete(this.file);
        }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.Failed = true;
            return false;
        }

        map.Reset();
        this.saved = map.TerrainRevision;
        this.SavedCount = 0;
        this.nextWrite = 0;
        this.Failed = this.unreadable = false;
        return true;
    }
}
