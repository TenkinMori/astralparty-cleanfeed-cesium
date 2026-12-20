using Core.Scene;
using UnityEngine;

namespace AstralCleanFeed
{
    internal static class FeedCamera
    {
        private static bool Available(Camera c, Camera ui)
        {
            return c != null && c != ui && c.isActiveAndEnabled && c.targetTexture == null;
        }

        internal static Camera Select(Camera ui, out string mode)
        {
            var battle = BattleSceneController.inst;
            if (battle != null)
            {
                var director = battle.directorManager;
                if (director != null && director.PKCamera != null)
                {
                    var pk = director.PKCamera.PKMainCamera;
                    if (Available(pk,ui)) { mode="PKMainCamera"; return pk; }
                }
                var board = battle.mainCamera;
                if (Available(board,ui)) { mode="Board"; return board; }
            }
            var main = Camera.main;
            if (Available(main,ui)) { mode="Main"; return main; }
            mode="Waiting";
            return null;
        }
    }
}
