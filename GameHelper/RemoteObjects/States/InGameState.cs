// <copyright file="InGameState.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.States
{
    using System;
    using System.Collections.Generic;
    using Coroutine;
    using CoroutineEvents;
    using GameOffsets.Objects.States;
    using GameOffsets.Objects.UiElement;
    using InGameStateObjects;
    using RemoteEnums;
    using GameHelper.Plugin;
    using GameHelper.Utils;

    /// <summary>
    ///     Reads InGameState Game Object.
    /// </summary>
    public class InGameState : RemoteObjectBase
    {
        private readonly InputTransitionGuard inputGuard = new();
        private IntPtr uiRootAddress;

        internal bool IsInputTransition =>
            Core.States.GameCurrentState is GameStateTypes.InGameState or GameStateTypes.EscapeState &&
            !this.inputGuard.Ready;

        /// <summary>
        ///     Gets the address of the UiRoot UiElement.
        /// </summary>
        internal IntPtr UiRootAddress => this.uiRootAddress;

        /// <summary>
        ///     Initializes a new instance of the <see cref="InGameState" /> class.
        /// </summary>
        /// <param name="address">address of the remote memory object.</param>
        internal InGameState(IntPtr address)
            : base(address)
        {
            Core.CoroutinesRegistrar.Add(CoroutineHandler.Start(
                this.OnPerFrame(), "[InGameState] Update Game State", int.MaxValue - 2));
        }

        /// <summary>
        ///     Gets the data related to the currently loaded world area.
        /// </summary>
        public WorldData CurrentWorldInstance { get; } = new(IntPtr.Zero);

        /// <summary>
        ///     Gets the data related to the current area instance.
        /// </summary>
        public AreaInstance CurrentAreaInstance { get; } = new(IntPtr.Zero);

        /// <summary>
        ///     Gets the UiRoot main child which contains all the UiElements of the game.
        /// </summary>
        public ImportantUiElements GameUi { get; } = new(IntPtr.Zero);

        /// <summary>
        ///     Gets the entity currently under the mouse cursor (monsters included).
        ///     <see cref="Entity.IsValid" /> is false when nothing is hovered.
        /// </summary>
        public Entity MouseOverEntity { get; } = new();

        /// <inheritdoc />
        internal override void ToImGui()
        {
            base.ToImGui();
            ImGuiHelper.IntPtrToImGui("UiRoot", this.uiRootAddress);
        }

        /// <inheritdoc />
        protected override void CleanUpData()
        {
            this.CurrentAreaInstance.Address = IntPtr.Zero;
            this.CurrentWorldInstance.Address = IntPtr.Zero;
            this.inputGuard.Reset();
            this.ClearHud();
        }

        private void ClearHud()
        {
            this.uiRootAddress = IntPtr.Zero;
            this.GameUi.Address = IntPtr.Zero;
            this.MouseOverEntity.Address = IntPtr.Zero;
        }

        /// <inheritdoc />
        protected override void UpdateData(bool hasAddressChanged)
        {
            var reader = Core.Process.Handle;
            var data = reader.ReadMemory<InGameStateOffset>(this.Address);
            this.CurrentAreaInstance.Address = data.AreaInstanceData;
            this.CurrentWorldInstance.Address = data.WorldData;

            if (Core.States.GameCurrentState is not (GameStateTypes.InGameState or GameStateTypes.EscapeState))
            {
                this.inputGuard.Reset();
                this.ClearHud();
                return;
            }

            // A switch can reuse both addresses. Never interpret a failed read as keyboard mode.
            var wasReady = this.inputGuard.Ready;
            if (data.InputStatePtr == IntPtr.Zero ||
                !reader.TryReadMemory<InputStateOffsets>(data.InputStatePtr, out var input) ||
                data.GameUiPtr == IntPtr.Zero ||
                !reader.TryReadMemory<UiElementBaseOffset>(data.GameUiPtr, out var ui) ||
                ui.Self != data.GameUiPtr)
            {
                this.inputGuard.Reset();
                this.ClearHud();
                if (wasReady)
                {
                    PluginLog.Write("HUD unavailable, waiting for a stable layout.", source: "Input");
                }

                return;
            }

            if (!this.inputGuard.Observe(input.Mode, data.GameUiPtr, ui.ParentPtr, Environment.TickCount64))
            {
                // ImportantUiElements also runs its own coroutine later in the frame.
                this.ClearHud();
                if (wasReady)
                {
                    PluginLog.Write($"HUD paused, observed mode {input.Mode}.", source: "Input");
                }

                return;
            }

            Core.GHSettings.EnableControllerMode = input.Mode == 1;
            this.uiRootAddress = ui.ParentPtr;
            this.GameUi.Address = data.GameUiPtr;
            this.MouseOverEntity.Address = this.ReadMouseOverEntityAddress(reader, data.MouseOverHostPtr);
            if (!wasReady)
            {
                PluginLog.Write($"HUD ready, mode {input.Mode}.", source: "Input");
            }
        }

        /// <summary>
        ///     Follows the MouseOver pointer chain (host -> sub -> entity) and returns the
        ///     address of the entity currently under the cursor, or <see cref="IntPtr.Zero" />
        ///     when nothing is hovered or any hop is invalid.
        /// </summary>
        private IntPtr ReadMouseOverEntityAddress(SafeMemoryHandle reader, IntPtr hostPtr)
        {
            if (hostPtr == IntPtr.Zero ||
                !reader.TryReadMemory<MouseOverHostStruct>(hostPtr, out var host) ||
                host.MouseOverSubPtr == IntPtr.Zero ||
                !reader.TryReadMemory<MouseOverSubStruct>(host.MouseOverSubPtr, out var sub))
            {
                return IntPtr.Zero;
            }

            return sub.EntityPtr;
        }

        private IEnumerator<Wait> OnPerFrame()
        {
            // TODO optimization: convert this into OnAreaChange.
            while (true)
            {
                yield return new Wait(GameHelperEvents.PerFrameDataUpdate);
                try
                {
                    if (this.Address != IntPtr.Zero)
                    {
                        this.UpdateData(false);
                    }
                }
                catch (Exception ex)
                {
                    this.inputGuard.Reset();
                    this.ClearHud();
                    Console.WriteLine($"[InGameState.OnPerFrame] {ex}");
                }
            }
        }
    }
}
