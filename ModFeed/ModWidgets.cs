using System;
using System.Reflection;
using System.Collections.Generic;
using CesiumLoader.SDK.Mods;
using FairyGUI;

namespace AstralCleanFeed
{
    // References are evidence of ownership only for simple, unpackaged widgets.
    internal sealed class ModWidgets
    {
        readonly Dictionary<Type,FieldInfo[]> fields=new Dictionary<Type,FieldInfo[]>();
        readonly HashSet<GObject> found=new HashSet<GObject>();
        readonly HashSet<string> allowed=new HashSet<string>();
        readonly Action<string> report;
        float next;
        int visits, checks, rounds;
        bool disabled,reported;
        internal ModWidgets(string keep,Action<string> log)
        {
            report=log;
            foreach(var name in (keep??"").Split(',', ';'))
                if(name.Trim().Length>0)allowed.Add(name.Trim());
        }
        internal bool Contains(GObject item)=>found.Count!=0 && found.Contains(item);
        internal void Refresh(float now)
        {
            if(disabled || now<next)return;
            next=now+0.25f;
            found.Clear();
            checks=0;
            try
            {
                var mods=ModRegistry.All;
                for(int i=0;i<mods.Count;i++)
                {
                    var ctx=mods[i];
                    if(ctx.Mod==null || ctx.IsCleaned || ctx.ModId=="AstralCleanFeed" || allowed.Contains(ctx.ModId))continue;
                    visits=0;
                    Inspect(ctx.Mod,0);
                }
                if(rounds++==0)report("自动识别已启用，注册模组数 "+mods.Count);
                if(!reported && found.Count>0){reported=true;report("自动识别到动态 UI 控件 "+found.Count);}
            }
            catch(Exception e)
            {
                disabled=true;
                found.Clear();
                report("自动识别已回退到固定规则 "+e.GetType().Name);
            }
        }
        FieldInfo[] Plan(Type type)
        {
            if(fields.TryGetValue(type,out var plan))return plan;
            var list=new List<FieldInfo>();
            foreach(var f in type.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic))
            {
                var t=f.FieldType;
                if(typeof(GObject).IsAssignableFrom(t) ||
                   (t.IsClass && t.Assembly==type.Assembly && !typeof(Delegate).IsAssignableFrom(t)))list.Add(f);
            }
            return fields[type]=list.ToArray();
        }
        void Inspect(object owner,int depth)
        {
            if(depth>2 || ++visits>32 || checks>2048)return;
            foreach(var f in Plan(owner.GetType()))
            {
                if(++checks>2048)return;
                object value;
                try {value=f.GetValue(owner);} catch {continue;}
                if(value==null || ReferenceEquals(owner,value))continue;
                if(value is GObject ui)
                {
                    if(!ui.isDisposed && ui.visible && ui.onStage && Simple(ui,0))found.Add(ui);
                }
                else if(depth<2 && value.GetType().Assembly==owner.GetType().Assembly)Inspect(value,depth+1);
            }
        }
        static bool Simple(GObject item,int depth)
        {
            if(depth>3 || item.packageItem!=null || item.name=="RoomTitleSettings" ||
               item.name=="OptiEngineRoomNameScroll")return false;
            var t=item.GetType();
            if(t==typeof(GTextField) || t==typeof(GGraph))return true;
            if(t!=typeof(GComponent))return false;
            var group=(GComponent)item;
            int n=group.numChildren;
            if(n<1 || n>24)return false;
            for(int i=0;i<n;i++)if(!Simple(group.GetChildAt(i),depth+1))return false;
            return true;
        }
    }
}
