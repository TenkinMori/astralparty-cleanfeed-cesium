using System;
using FairyGUI;
using AstralCleanFeed;
using CesiumLoader.SDK.Mods;
using System.Collections.Generic;
namespace CesiumLoader.SDK.Mods
{
 public class ModContext {public string ModId; public object Mod; public bool IsCleaned;}
 public static class ModRegistry {public static List<ModContext> All=new();}
}
static class AutoTest
{
 class Fake { internal Helper helper=new(); }
 class Helper
 {
  internal GComponent widget=new GComponent{children={new GGraph(),new GTextField()}};
  internal GObject native=new GTextField{packageItem=new object()};
  internal GComponent mixed=new GComponent{children={new GGraph(),new GComponent{packageItem=new object()}}};
 }
 public static void Run()
 {
  var m=new Fake(); var h=m.helper;
  ModRegistry.All.Add(new ModContext{ModId="FutureMod",Mod=m});
  var root=new GComponent{children={h.widget,h.native,h.mixed}};
  var hidden=new List<GObject>();
  var filter=new UiFilter("original","",hidden.Add){Auto=new ModWidgets("",Console.Error.WriteLine)};
  filter.Auto.Refresh(1);filter.Scan(root);
  if(hidden.Count!=1 || hidden[0]!=h.widget)throw new Exception("ownership");
  var skip=new ModWidgets("FutureMod",Console.Error.WriteLine);
  skip.Refresh(1);if(skip.Contains(h.widget))throw new Exception("skip");
  var old=h.widget; h.widget=null; filter.Auto.Refresh(1.1f);
  if(!filter.Auto.Contains(old))throw new Exception("cache");
  filter.Auto.Refresh(1.3f);if(filter.Auto.Contains(old))throw new Exception("released");
  Console.Error.WriteLine("PASS ownership, native, mixed, skip, cache, release");
 }
}
