using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using GameHelper;
using GameHelper.RemoteObjects.UiElement;
using GameHelper.RemoteObjects.States.InGameStateObjects;
using Conquerors;
void Check(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);}
void Cards(UiElementBase grid){
    int[] count=[272,54,91,177,199,48,56,38], power=[5,18,9,6,9,32,32,32];
    for (var i=0;i<8;i++) {
        var p=grid.At(i,0);grid.At(i,1);
        var row=Reader.Alloc();
        Reader.Put(p.Address+0x2D8,0,row);
        Reader.Put(p.Address+0x2D8,16,count[i]);
        Reader.Put(row,0,Reader.Str("Troop"+i));Reader.Put(row,29,Reader.Str("兵"+i));Reader.Put(row,77,power[i]);
    }
}
var ui=new ImportantUiElements();
var r=new BattleReader();
foreach (int k in new[]{15,16,18}){
    var map=new UiElementBase();var layer=map.At(k);Cards(layer.At(3,1));
    var mission=layer.At(0);mission.IsVisible=false;
    var details=map.At(20,1);details.At(0).Text="喧鬧獸園";var body=details.At(25);
    body.At(1,0,0,2).Text="10,548";Cards(body.At(2,0));body.At(3,2,0,1).Text="7,032";body.At(3,1,0,1).Text="Siege Weapon";
    var b=r.Read(ui,map,false);
    Check(b?.Enemy is {Name:"喧鬧獸園",Power:10548,RequiredPower:7032,Layout.SiegeColumn:3} && b.Enemy.Slots[0]?.Count==199 && b.Enemy.Slots[4]?.Count==272,"layer "+k+" endgame power, rows and Back 3");
    var cost=body.At(3,2,0,1);
    var power=body.At(3,2,1,1);
    cost.Text="3,529";power.Text="4,339";power.Position=new(510,0);
    Check(r.Read(ui,map,false)?.Enemy is { RequiredPower:4339,Layout.SiegeColumn:3 },"dual costs 3529 / 4339");
    cost.Text="9,000";
    Check(r.Read(ui,map,false)?.Enemy?.RequiredPower==4339,"left cost higher than power");
    cost.Position=new(700,0);
    Check(r.Read(ui,map,false)?.Enemy?.RequiredPower==9000,"reversed child order");
    cost.Position=default;power.IsVisible=false;cost.Text="7,032";
    Check(r.Read(ui,map,false)?.Enemy?.RequiredPower==7032,"hidden stale label");
    var row=Reader.Alloc();Reader.Put(mission.Address+0x3F0,0,row);
    Reader.Put(row,0,Reader.Str("Conquerors_Picts_Ritual_Endgame"));Reader.Put(row,24,Reader.Str("Ritual"));
    Reader.Put(row,40,(byte)1);Reader.Put(row,41,7032);Reader.Put(row,65,2);Reader.Put(row,69,4);
    Check(r.Read(ui,map,false)?.Enemy?.Layout.SiegeColumn==3,"reject stale mission");
    details.At(0).Text="Ritual";
    Check(r.Read(ui,map,false)?.Enemy?.Layout.SiegeColumn==2,"matching endgame ritual Back 2");
    body.At(1,0,0,2).Text="10,547";
    Check(r.Read(ui,map,false)==null,"reject inconsistent total");
    mission.IsVisible=true;mission.At(0,1,2).Text="Ritual";
    var story=mission.At(0,0,1,0,0);
    story.At(2,2,1,1).Text="7032";Cards(story.At(0,0));story.At(1,0,0,2).Text="10548";
    Reader.Put(row,0,Reader.Str("Conquerors_G3Q3_PictsRitual"));
    Check(r.Read(ui,map,false)?.Enemy is {Power:10548,RequiredPower:7032,Layout.SiegeColumn:2},"reordered Act 3 ritual");
    story.At(1,0,0,2).Text="10549";
    Check(r.Read(ui,map,false)==null,"check reordered total");
}
// Recreate both observed gamepad tab orders and the Arid Reservoir selection.
foreach (var (host, tab, detail) in new[] { (21, 2, 22), (22, 3, 21) })
{
    var root = new UiElementBase();
    root.At(23,2,3,0); // Social menu
    Check(BattleReader.ControllerMap(root) == null, "ignore unrelated controller menus");
    var tabs = root.At(host,2);
    tabs.At(19);
    var map = tabs.At(tab,0);
    map.At(0,9);
    var layer = map.At(17);
    layer.At(0).IsVisible = false;
    layer.At(3,1,7,0);
    var panel = map.At(detail,1);
    panel.At(0).Text = "乾涸蓄水池";
    var body = panel.At(25);
    body.At(1,0,0,2).Text = "1,823";
    body.At(3,1,0,1).Text = "攻城兵器";
    body.At(3,2,0,1).Text = "1,215";
    void Fill(UiElementBase grid, int[] quantities, int[] values)
    {
        for (int i=0;i<quantities.Length;i++)
        {
            var p=grid.At(i,0);grid.At(i,1);
            var row=Reader.Alloc();
            Reader.Put(p.Address+0x2D8,0,row);
            Reader.Put(p.Address+0x2D8,16,quantities[i]);
            Reader.Put(row,0,Reader.Str("Type"+i));Reader.Put(row,29,Reader.Str("隊"+i));Reader.Put(row,77,values[i]);
        }
    }
    Fill(body.At(2,0),[38,10,38,29,49,9,18,29],[5,21,5,7,7,31,13,6]);
    var stale = map.At(detail+1);
    stale.At(1,0).Text="Old";
    stale.At(1,25,1,0,0,2).Text="10548";
    Cards(stale.At(1,25,2,0));
    stale.IsVisible=false;
    Check(BattleReader.ControllerMap(root)==map,"resolve pad world map");
    var initial=r.ReadController(root,map,false);
    Check(initial?.Enemy is { Name:"乾涸蓄水池", Power:1823, RequiredPower:1215, Layout.SiegeColumn:3 }
        && initial.Enemy.Slots[0]?.Count==49 && !initial.RosterLoaded,"live pad formation without selector");
    var selector=root.At(host+4);
    var army=selector.At(0,0,1,0);
    army.At(0,0,1,1,1,7,0);
    Cards(army.At(0,1,0,1,1));
    Fill(army.At(1,1,2),[463,1709,1542,264,934,577,697,818,519,2788],[11,6,5,8,11,40,6,6,6,1]);
    var editing=r.ReadController(root,map,false);
    Check(editing is {Editing:true,RosterLoaded:true,Reserves.Length:10} && editing.Army.All(c=>c.Stack==null)
        && editing.Reserves[5].Stack?.Count==577,"pad reserves exclude commanders");
    selector.IsVisible=false;
    Check(r.ReadController(root,map,false) is {Editing:false,RosterLoaded:true,Reserves.Length:10},"keep loaded pad reserves");
    map.At(detail).IsVisible=false;
    Check(r.ReadController(root,map,false)==null,"no stale pad enemy");
    tabs.At(tab).IsVisible=false;
    Check(BattleReader.ControllerMap(root)==null,"close pad map");
}
namespace GameHelper{
static class Core {public static readonly Reader Process=new();}
sealed class Reader{
    static nint next=10000;
    static Dictionary<nint,byte[]> data=new();
    public static nint Alloc()=>next+=4096;
    public static void Put<T>(nint a,int at,T v) where T:unmanaged{
        if(!data.ContainsKey(a)) data[a]=new byte[512];
        MemoryMarshal.Write(data[a].AsSpan(at),in v);
    }
    public static nint Str(string s){var x=Alloc();var buf=new byte[256];Encoding.Unicode.GetBytes(s).CopyTo(buf,0);data[x]=buf;return x;}
    public bool TryRead<T>(nint a,out T value) where T:unmanaged{
        if(data.TryGetValue(a,out var bytes)){value=MemoryMarshal.Read<T>(bytes);return true;}
        value=default;return a==0xA10;
    }
}}
namespace GameHelper.RemoteObjects.States.InGameStateObjects{
class ImportantUiElements{public nint Address=>0;public UiElementBase? GetPanelAt(nint a)=>null;}}
namespace GameHelper.RemoteObjects.UiElement{
class UiElementBase{
    static Dictionary<nint,string> labels=new();
    public nint Address{get;}=Reader.Alloc();
    public string Text{set=>labels[Address]=value;}
    public static string ReadLabelText(nint a)=>labels.GetValueOrDefault(a,"");
    public Vector2 Position{get; set;}public Vector2 Size=>default;
    public bool IsVisible{get;set;}=true;
    List<UiElementBase> children=new();
    public int TotalChildrens=>children.Count;
    public UiElementBase? this[int i]=>i<children.Count?children[i]:null;
    public UiElementBase At(params int[] indices){var current=this;foreach(int i in indices){while(current.children.Count<=i)current.children.Add(new());current=current.children[i];}return current;}
}}
