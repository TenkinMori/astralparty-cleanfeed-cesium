using System;
using System.Collections.Generic;
using AstralCleanFeed;
using FairyGUI;
using UI;
namespace FairyGUI
{
 public class GObject { public object packageItem; public string name; public bool touchable; public int sortingOrder; public bool visible=true,onStage=true,isDisposed=false; }
 public class GGraph:GObject {}
 public class GTextField:GObject { public bool UBBEnabled; public string text; }
 public class GComponent:GObject {
  public List<GObject> children=new();
  public int numChildren=>children.Count;
  public GObject GetChildAt(int i)=>children[i];
 }
}
namespace UI
{
 public class UIChat_Com:GComponent {}
 public class UIAccountInfo_Button_UID:GComponent {}
 public class UICom_RoomSetting:GComponent { public GObject txt_RoomId=new(),txtField_PSW=new(); }
}
static class UiTest
{
 public static void Run()
 {
  var leaf=new GObject{name="OptiEngineRoomNameText"};
  var mixed=new GComponent{name="RoomTitleSettings",children={leaf,new GObject{name="list_Setting"}}};
  var room=new UICom_RoomSetting{children={mixed}};
  var chat=new UIChat_Com();
  var uid=new UIAccountInfo_Button_UID();
  var mod=new GComponent{name="PvePanelHands"};
  var custom=new GObject{name="custom"};
  var root=new GComponent{children={room,chat,uid,mod,custom,new GObject{name="Custom"},new GObject{name="custom",visible=false}}};
  void Check(string mode,params GObject[] expected){
   var hidden=new HashSet<GObject>();
   new UiFilter(mode," extra; custom, ",x=>hidden.Add(x)).Scan(root);
   if(!hidden.SetEquals(expected))throw new Exception(mode);
  }
  GComponent Box(string s)=>new GComponent{children={new GGraph(),new GTextField{UBBEnabled=true,text=s}}};
  var badge=Box("[color=#5AA9FF]攻 1[/color]   [color=#6DE0A2]防 2[/color]");
  var tip=Box("[b]A[/b]\n[color=#5AA9FF]攻击 1[/color]\n[color=#6DE0A2]防御 2[/color]   [color=#FFCF66]生命 3[/color]");
  tip.sortingOrder=30000;
  root.children.Add(new GComponent{children={badge,Box("攻 1   防 2"),Box("[color=#5AA9FF]攻 1[/color]")}});
  root.children.Add(tip);
  var stats=new GComponent{name="__CesiumPlayerBehavior_EscPanel"};
  var thanks=new GComponent{name="__CesiumAutoThanks_EscPanel"};
  var like=new GComponent{name="__CesiumAutoThanks_HeroLikeBtn"};
  root.children.Add(new GComponent{children={stats,thanks,like,new GObject{name="btn_Setting"},new GObject{name="emoji"}}});
  const string oddsText="[size=40]击杀 [color=#FF5555]8.3%[/color][/size]（目标防御）\n预计伤害 1\n击倒奖励 +6 星币\n已计入实际牌点";
  var odds=new GTextField{sortingOrder=9000,UBBEnabled=true,text=oddsText};
  var defense=new GTextField{sortingOrder=9000,text="该闪避"};
  root.children.Add(new GComponent{children={odds,defense,
   new GTextField{text=oddsText},new GTextField{sortingOrder=9000,text="击杀"},
   new GTextField{sortingOrder=9000,text=oddsText,packageItem=new object()},
   new GTextField{sortingOrder=9000,text=oddsText,touchable=true}}});
  Check("original",odds,defense,stats,thanks,like,badge,tip,leaf,mod,custom);
  Check("privacy",odds,defense,stats,thanks,like,badge,tip,leaf,mod,custom,room.txt_RoomId,room.txtField_PSW,chat,uid);
  Check("clean");Check("invalid");
  Console.Error.WriteLine("UI tests passed");
 }
}

