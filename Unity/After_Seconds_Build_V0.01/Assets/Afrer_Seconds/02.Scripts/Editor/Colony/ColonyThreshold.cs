using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class ColonyThreshold
{
    public static void Build(Transform passages,ColonyLink link,int sector,int a,int b,string[] names)
    {
        if(sector!=a && sector!=b)return;
        string route=link.a+"-"+link.b;
        if(a==b)
        {
            var segment=ColonyArt.Group(passages,route,link.points[0]);
            ColonyShell.Tunnel(segment,link);
            ColonyCargo.Dress(segment,link,false,false);
            return;
        }
        var points=link.points;
        int middle=points.Length/2;
        bool startSide=sector==a;
        var half=startSide?points.Take(middle+1).ToArray():points.Skip(middle).ToArray();
        var section=new ColonyLink{a=link.a,b=link.b,sector=sector,half=link.half,points=half};
        var bore=ColonyArt.Group(passages,route,half[0]);
        ColonyShell.Tunnel(bore,section,sector==link.sector?"":"-return");

        ColonyCargo.Dress(bore,section,!startSide,startSide);
        var center=points[middle];
        Vector3 dir=(points[middle+1]-points[middle-1]).normalized*(startSide?1:-1);
        Vector3 flat=Vector3.ProjectOnPlane(dir,Vector3.up).normalized;
        var gate=ColonyArt.Group(bore,"Transfer "+route);
        // The threshold touches both routes in world coordinates. Each scene owns only its side.
        gate.position=center-dir*1.15f;
        gate.rotation=Quaternion.LookRotation(flat);
        var target=gate.gameObject.AddComponent<ColonyPortal>();
        int other=startSide?b:a;
        target.destination=ColonyLevelEntry.Scenes[other];
        target.regionLabel=names[other];
        target.arrival=DistanceOnPath(points,middle,startSide?1:-1,2.64f)+Vector3.up*.12f;
        var trigger=gate.GetComponent<BoxCollider>();
        trigger.isTrigger=true;trigger.center=new Vector3(0,1.08f,0);trigger.size=new Vector3(link.half*2.03f,2.56f,.68f);
        var body=gate.gameObject.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;
        var frame=ColonyArt.Group(bore,"Transfer bulkhead");frame.position=center;
        frame.rotation=gate.rotation;
        float width=link.half;
        float leafHeight=ColonyShell.ArchCrown(width)+.15f;
        foreach(int side in new[]{-1,1})
        {
            ColonyArt.Box(frame,"Pocket door leaf",new Vector3(side*width*.5f,leafHeight*.5f-.03f,0),new Vector3(width-.012f,leafHeight,.16f),ColonyArt.Surface("wallsteel"));
            ColonyArt.Box(frame,"Recessed stiffener",new Vector3(side*width*.82f,1.3f,-.11f),new Vector3(.14f,2.6f,.09f),ColonyArt.Surface("dark"),false);
            ColonyArt.Box(frame,"Safety bar",new Vector3(side*width*.49f,1.10f,-.10f),new Vector3(width*.84f,.055f,.08f),ColonyArt.Surface("orange"),false);
            ColonyArt.Box(frame,"Vision panel seal",new Vector3(side*width*.34f,1.65f,-.10f),new Vector3(.47f,.25f,.06f),ColonyArt.Surface("dark"),false);
            ColonyArt.Box(frame,"Wired glass",new Vector3(side*width*.34f,1.65f,-.14f),new Vector3(.41f,.19f,.025f),ColonyArt.Surface("glass"),false);
        }
        ColonyArt.Box(frame,"Passage indicator",new Vector3(0,2.46f,-.09f),new Vector3(.62f,.08f,.045f),ColonyArt.Surface("light"),false);
    }

    static Vector3 DistanceOnPath(Vector3[] points,int start,int step,float distance)
    {
        int i=start;
        while(i+step>=0 && i+step<points.Length)
        {
            var segment=points[i+step]-points[i];
            if(distance<=segment.magnitude)return points[i]+segment.normalized*distance;
            distance-=segment.magnitude;i+=step;
        }
        return points[i];
    }
}