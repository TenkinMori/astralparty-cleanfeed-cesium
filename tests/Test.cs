using System;
using System.IO;
using AstralCleanFeed;
SelectionTest.Run(); UiTest.Run(); AutoTest.Run();
using var feed=new LocalFeed(".");
feed.Start(true,144);
Console.WriteLine("ready");
while(true)
{
    var cmd=Console.ReadLine();
    if(cmd==null||cmd=="stop")break;
    if(cmd=="frame")feed.Set(File.ReadAllBytes("test.jpg"));
    if(cmd=="raw" || cmd=="reverse")
    {
        var pixels=feed.Acquire(1280*720*4);
        Array.Clear(pixels);
        for(int y=0;y<720;y++)
            for(int i=y*1280*4;i<(y+1)*1280*4;i+=4)
                pixels[i+(y<360?2:0)]=255;
        feed.Set(pixels,1280,cmd=="reverse"?-720:720);
    }
    if(cmd=="full"){
        var pixels=feed.Acquire(1920*1080*4);
        pixels[0]=155;pixels[1]=53;pixels[2]=191;
        feed.Set(pixels,1920,1080);
    }
    if(cmd=="packed" || cmd=="qhd16"){
        int w=cmd=="packed"?1280:2560,h=w*9/16;
        if(!feed.Backlogged){
            var pixels=feed.Acquire(w*h*2);
            if(w==1280)for(int i=0;i<pixels.Length;i+=2){
                pixels[i]=(byte)(i<w*h?0:31);pixels[i+1]=(byte)(i<w*h?248:0);
            }
            feed.Set(pixels,-w,h);
        }
    }
    if(cmd=="qhd" && !feed.Backlogged){
        var pixels=feed.Acquire(2560*1440*4);
        pixels[0]=32;
        feed.Set(pixels,2560,1440);
    }
    if(cmd=="clear")feed.Set(null);
    Console.WriteLine(feed.Wanted?"wanted":"idle");
}




