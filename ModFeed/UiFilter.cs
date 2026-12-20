using System;
using System.Collections.Generic;
using FairyGUI;
using UI;

namespace AstralCleanFeed
{
    internal sealed class UiFilter
    {
        private readonly HashSet<string> names=new HashSet<string>{
            "OptiEngine_Overlay","OptiEngine_Panel","OptiEngine_Blob","OptiEngine_Toast",
            "OptiEngineAttackMarkButton","OptiEngineFillBotsRow","OptiEngineRoomNameBlock",
            "OptiEngineRoomNameText","NoBotFillBotsRow","cesium-hand-count",
            "cesium-megas-bombardment","cesium-monster-cd","cesium-monster-cd-bg",
            "cesium-monster-gold","cesium-offline-badge","cesium-skill-cooldown",
            "cesium-zhao-pursuit","CombatOdds.overlay","ForkDirectionMod",
            "PvePanelBattle","PvePanelGridMap","PvePanelHands","PvePanelLeft",
            "PvePanelRight","PvePanelTip","PveWaveForecastMod","PinnedRelicsMod.Row",
            "PinnedRelicsMod.Tooltip","ToysBadgeMod.Badge","ToysBadgeMod.ModLabGroup",
            "ToysBadgeMod.Tooltip","ToysBadgeMod.Icon","__CesiumPlayerBehavior_TabStatsOverlay",
            "__CesiumPlayerBehavior_EscPanel","__CesiumAutoThanks_EscPanel",
            "__CesiumAutoThanks_HeroLikeBtn","MapPeekOverlay","RelicPeekOverlay","ShopPeekOverlay","SkinChanceOverlay"
        };
        internal readonly string Mode;
        internal ModWidgets Auto;
        private readonly Action<GObject> hide;
        private int walked;
        internal UiFilter(string mode,string extra,Action<GObject> hide)
        {
            Mode=mode=="original" || mode=="privacy" ? mode : "clean";
            this.hide=hide;
            foreach(string part in (extra??"").Split(',', ';'))
            {
                var name=part.Trim();
                if(name.Length>0)names.Add(name);
            }
        }
        internal void Scan(GObject root)
        {
            walked=0;
            if(Mode!="clean") Visit(root,0);
        }
        // CombatOddsMod.PlayerAttrOverlay uses unnamed boxes for both widgets.
        private static bool IsPlayerAttrBox(GComponent box)
        {
            if(box.numChildren!=2 || !string.IsNullOrEmpty(box.name) ||
               !(box.GetChildAt(0) is GGraph) ||
               !(box.GetChildAt(1) is GTextField label) || !label.UBBEnabled)return false;
            string text=label.text;
            if(string.IsNullOrEmpty(text))return false;
            return (text.StartsWith("[color=#5AA9FF]攻 ",StringComparison.Ordinal) &&
                    text.Contains("[/color]   [color=#6DE0A2]防 ") && text.EndsWith("[/color]",StringComparison.Ordinal))
                || (box.sortingOrder==30000 && text.Contains("[color=#5AA9FF]攻击 ") &&
                    text.Contains("[color=#6DE0A2]防御 ") && text.Contains("[color=#FFCF66]生命 "));
        }
        // CombatOdds creates a single unnamed GTextField through reflection.
        // UBB may be disabled when the game's rich text support is unavailable.
        private static bool IsFightOdds(GObject node)
        {
            if(node.sortingOrder!=9000 || !(node is GTextField label) ||
               node.packageItem!=null || node.touchable || !string.IsNullOrEmpty(node.name))return false;
            string s=label.text;
            return !string.IsNullOrEmpty(s) && (
                (s.Contains("击杀") && (s.Contains("目标防御") || s.Contains("预计伤害"))) ||
                s.Contains("已计入实际牌点") || s.Contains("击倒奖励") ||
                s.Contains("该防御") || s.Contains("该闪避") || s.Contains("必闪") ||
                s.Contains("防闪都行") || s.Contains("等对方投骰"));
        }
        private void Visit(GObject node,int depth)
        {
            if(node==null || node.isDisposed || !node.visible || (depth==0 && !node.onStage))return;
            if(++walked>18000 || depth>90)throw new InvalidOperationException("UI hierarchy limit");
            if(depth>0 && ((!string.IsNullOrEmpty(node.name) && names.Contains(node.name)) || IsFightOdds(node) || (Auto!=null && Auto.Contains(node))))
            {
                hide(node);
                return;
            }
            if(Mode=="privacy")
            {
                if(node is UIChat_Com || node is UIAccountInfo_Button_UID){ hide(node);return; }
                if(node is UICom_RoomSetting room)
                {
                    hide(room.txt_RoomId);
                    hide(room.txtField_PSW);
                }
            }
            // RoomTitleSettings can also contain the original settings list.
            if(node is GComponent group)
            {
                if(depth>0 && IsPlayerAttrBox(group)){ hide(group);return; }
                for(int i=0,n=group.numChildren;i<n;i++)Visit(group.GetChildAt(i),depth+1);
            }
        }
    }
}
