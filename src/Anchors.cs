using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SilkPoint;

// Local coordinates in the stock animation grid. No texture reads in game.
internal static class Anchors
{
    static readonly Dictionary<string,(bool flip, Vector2[] points)> table=new();
    static Anchors(){
        using var reader=new StreamReader(typeof(Anchors).Assembly.GetManifestResourceStream("Anchors.txt"));
        while(reader.ReadLine() is string line){
            var parts=line.Split('|');
            var v=parts[2].Split(' ').Select(int.Parse).ToArray();
            var points=new Vector2[8];
            for(int j=0;j<8;j++)points[j]=new Vector2(v[2*j],v[2*j+1])/64f;
            table[parts[0]]=(parts[1]=="1",points);
        }
    }
    // The horizontal samples bracket the torso. Their midpoint height is independent
    // of aim, stride timers and recoil, including while a landing frame is held.
    public static bool Body(string name,out float height,out float reach){
        height=reach=0;
        if(!table.TryGetValue(name,out var row))return false;
        var p=row.points;
        height=(p[0].y+p[4].y)*.5f;
        reach=Mathf.Abs(p[row.flip?3:1].x);
        return true;
    }
    public static int Count=>table.Count;
    public static Vector2 For(string name,Vector2 local,bool wall,bool air,out float flip){
        int idx=local.x<0?(local.y>0?1:local.y<0?7:0):
            local.x>0?(local.y>0?3:local.y<0?5:4):local.y>0?2:6;
        bool ok=table.TryGetValue(name??"",out var row);
        flip=local.x>0 || (local.x==0 && (ok?row.flip:wall))?-1f:1f;
        if(ok)return row.points[idx];
        return new Vector2(-flip*.84f,(air?-.55f:-.32f)+local.y*.32f);
    }
}
