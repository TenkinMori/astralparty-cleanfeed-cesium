using System;
using Core.Scene;
using UnityEngine;
using AstralCleanFeed;

namespace UnityEngine
{
    class Camera
    {
        public static Camera main;
        public bool isActiveAndEnabled=true;
        public object targetTexture;
    }
}
namespace Core.Scene
{
    class BattleSceneController
    {
        public static BattleSceneController inst;
        public Camera mainCamera;
        public Director directorManager;
    }
    class Director { public Manager PKCamera; }
    class Manager { public Camera PKMainCamera; }
}
static class SelectionTest
{
    public static void Run()
    {
        var ui=new Camera();
        var board=new Camera();
        var pk=new Camera{isActiveAndEnabled=false};
        void Expect(Camera expected, string label)
        {
            if(FeedCamera.Select(ui,out var mode)!=expected || mode!=label) throw new Exception(label);
        }
        Camera.main=board;
        Expect(board,"Main");
        var state=BattleSceneController.inst=new BattleSceneController{mainCamera=board};
        Expect(board,"Board");
        state.directorManager=new Director{PKCamera=new Manager{PKMainCamera=pk}};
        Expect(board,"Board");
        pk.isActiveAndEnabled=true;
        Expect(pk,"PKMainCamera");
        board.isActiveAndEnabled=false;
        Camera.main=null;
        Expect(pk,"PKMainCamera");
        pk.targetTexture=new object();
        Expect(null,"Waiting");
        pk.targetTexture=null;
        pk.isActiveAndEnabled=false;
        board.isActiveAndEnabled=true;
        Expect(board,"Board");
        BattleSceneController.inst=null;
        Camera.main=ui;
        Expect(null,"Waiting");
        Console.Error.WriteLine("PASS 8 camera selection checks");
    }
}
