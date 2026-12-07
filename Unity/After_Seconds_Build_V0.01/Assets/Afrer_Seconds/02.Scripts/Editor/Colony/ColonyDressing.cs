using System.Collections.Generic;
using UnityEngine;

public static class ColonyDressing
{
    static readonly Dictionary<string,string[]> Bays = new Dictionary<string,string[]>
    {
        { "H01", new[] { "B5/RD_WaitingBench.fbx", "1F/F1_KeyBoard.fbx" } },
        { "H02", new[] { "B1/BL_DiningSet.fbx", "B5/OD_SealedMealCart.fbx", "B1/BL_DiningSet.fbx" } },
        { "H03", new[] { "B5/S1_IsolationBed.prefab", "B5/S1_IsolationBed.prefab", "B5/S1_IsolationBed.prefab", "B5/RD_PersonalLocker.fbx" } },
        { "H04", new[] { "B5/P01_IsolationBunk.prefab", "B5/RD_LivingBed.fbx", "B5/P01_IsolationBunk.prefab", "B5/RD_BootDryingRack.fbx" } },
        { "H05", new[] { "B5/RD_LivingBed.fbx", "B5/S1_PersonalLocker.prefab" } },
        { "H06", new[] { "B5/S1_PersonalLocker.prefab", "B5/RD_VitalCart.fbx" } },
        { "H07", new[] { "B5/RD_DoubleWashSink.fbx", "B5/RD_CompactToilet.fbx", "B1/BL_ShowerCubicle.fbx" } },
        { "H08", new[] { "B5/RD_PrivacyCurtain.fbx", "B5/RD_MedicalBed.fbx", "B5/SF_MedicationCabinet.fbx" } },
        { "H09", new[] { "B5/RD_MealTransportCart.fbx", "B5/RD_TrayDishwasher.fbx" } },
        { "H10", new[] { "B1/BL_LaundryMachine.fbx", "B5/RD_LinenRack.fbx" } },
        { "X01", new[] { "B4/BF_TrajectoryGantry.fbx", "B4/BX_StimulusWall.fbx", "B4/BO_TrialControlConsole.fbx", "B4/BX_AcousticPartition.fbx", "B4/LB_AcquisitionCart.fbx", "B4/BX_StimulusWall.fbx", "B4/BF_TrajectoryGantry.fbx", "B4/BX_OperatorIsland.fbx" } },
        { "R01", new[] { "B5/OD_ClosedPPEReturn.fbx", "B5/OD_CleanPPEDispenser.fbx" } },
        { "R02", new[] { "B5/ID_ChromatographyStack.fbx", "B5/ID_PipetteWorkstation.fbx", "B5/CP_DrawerBench.fbx" } },
        { "R03", new[] { "B3/BS_AccessionBench.fbx", "B3/BR_B3_SterileTrayRack.fbx" } },
        { "R04", new[] { "B3/BS_DeepFreezer.fbx", "B5/ID_CryoDrawerBank.fbx", "B3/BS_ColdCabinet.fbx" } },
        { "R05", new[] { "B4/BX_DualReviewStation.fbx", "B4/BO_AcquisitionRack.fbx" } },
        { "R06", new[] { "B1/BL_ResearchDesk.fbx", "B5/SC_RecordArchive.fbx" } },
        { "R07", new[] { "B3/BS_ServerRack_1.fbx", "B3/BS_ServerRack_2.fbx", "B3/BS_ArchiveUPS.fbx", "B3/BS_ServerRack_1.fbx" } },
        { "R08", new[] { "B5/SF_ArchiveCaseRack.fbx", "B4/BF_RecordRack.fbx", "B5/SF_ArchiveCaseRack.fbx" } },
        { "R09", new[] { "B1/BL_PresentationBoard.fbx", "B5/SF_TaskChair.fbx" } },
        { "W01", new[] { "B1/BL_DiningSet.fbx", "B1/BL_ServingCounter.fbx", "B1/BL_DiningSet.fbx", "B1/BL_DiningSet.fbx" } },
        { "W02", new[] { "B5/SF_MealAssemblyIsland.fbx", "B5/RD_TrayDishwasher.fbx", "B5/SF_ColdStorage.fbx" } },
        { "W03", new[] { "B5/RD_TrayDishwasher.fbx", "B5/SF_LinenReturnCart.fbx" } },
        { "W04", new[] { "B1/BL_StaffBunk.fbx", "B5/RD_LivingDesk.fbx", "B1/BL_StaffBunk.fbx" } },
        { "W05", new[] { "B1/BL_StaffBunk.fbx", "B5/RD_LivingDesk.fbx", "B5/RD_PersonalLocker.fbx" } },
        { "W06", new[] { "B5/RD_DoubleWashSink.fbx", "B1/BL_LaundryMachine.fbx" } },
        { "W07", new[] { "B5/RD_MedicalBed.fbx", "B5/SF_MedicationCabinet.fbx" } },
        { "W08", new[] { "B1/BL_LoungeSofa.fbx", "B5/RD_LivingDesk.fbx" } },
        { "C01", new[] { "B5/SC_VideoWall.fbx", "B5/SC_OperatorDesk_B.fbx", "B5/SC_IncidentReview.fbx", "B5/SC_RecorderRack.fbx", "B5/SC_OperatorDesk_A.fbx", "B5/SC_NetworkRack.fbx" } },
        { "C02", new[] { "1F/F1_InspectionCounter.fbx", "B5/SR_CredentialStation.fbx" } },
        { "C03", new[] { "B5/SC_GearLockers.fbx", "B5/SF_DeconChangeBench.fbx" } },
        { "C04", new[] { "B5/SC_RecorderRack.fbx", "B5/SF_SR_AVServiceRack.fbx", "B5/SC_RadioDutyStation.fbx" } },
        { "C05", new[] { "B4/BX_EquipmentCaseRack.fbx", "B5/SR_EvidenceCabinet.fbx" } },
        { "C06", new[] { "B5/SC_IncidentReview.fbx", "B5/SC_OperatorDesk_B.fbx", "B5/SF_SC_NetworkRack.fbx" } },
        { "P01", new[] { "1F/F1_PalletStack.fbx", "1F/F1_HandTruck.fbx", "B5/OD_PalletLoad_0.fbx" } },
        { "P02", new[] { "B5/OD_WarehouseRack_1.fbx", "B5/OD_WarehouseRack_2.fbx", "B5/OD_PalletLoad_1.fbx" } },
        { "P03", new[] { "B5/OD_WarehouseRack_0.fbx", "B3/BS_ColdCabinet.fbx" } },
        { "P04", new[] { "B2/BC_ToolTrolley.fbx", "B2/BM_MechanicalSparesRack.fbx", "B2/BC_MaintenanceBench.fbx" } },
        { "P05", new[] { "B2/BN_DayTank.fbx", "B2/BM_PowerTransformer.fbx", "B2/BD_FilterHeaders.fbx", "B5/RD_ValveManifold.fbx" } },
        { "P06", new[] { "B3/BS_ArchiveUPS.fbx", "B5/SC_UPSRack.fbx", "B5/SC_UPSRack.fbx" } },
        { "P07", new[] { "B2/BN_SurgeReservoir.fbx", "B5/SF_ValveManifold.fbx", "B2/BM_WaterFilterSkid.fbx" } },
        { "P08", new[] { "B2/BM_AirFilterSkid.fbx", "B2/BD_FanFlexibleJoint.fbx", "B5/SF_AirHandlingUnit.fbx" } },
        { "P09", new[] { "B5/RD_SanitaryBasin.fbx", "B5/SF_LinenReturnCart.fbx" } },
        { "P10", new[] { "B3/BS_SealedWasteStation.fbx", "1F/F1_PalletJack.fbx" } },
    };

    // Fit perimeter work bays between the doors, leaving a clear route from each opening to the room centre.
    static Vector3 PickBay(ColonyRoom r,List<Vector3> placed,int index,bool inside)
    {
        Vector3 pick=default;float best=float.NegativeInfinity;
        for(int i=0;i<96;i++)
        {
            float a=(i+.23f+index*.32f)*2*Mathf.PI/96;
            Vector3 rim=ColonyShell.Outline(r,a);
            Vector3 pos=inside?rim*.63f:rim-rim.normalized*2.0f;
            float space=float.PositiveInfinity;
            foreach(var door in r.doors)
            {
                Vector3 axis=door.at.normalized;float u=Mathf.Clamp(Vector3.Dot(pos,axis),0,door.at.magnitude);
                space=Mathf.Min(space,Vector3.Distance(pos,axis*u)-door.half);
            }
            foreach(var f in r.fixtures) space=Mathf.Min(space,Vector3.Distance(pos,f.pos)-1.0f);
            foreach(var other in placed)space=Mathf.Min(space,Vector3.Distance(pos,other)-1.5f);
            if(space>best){best=space;pick=pos;}
        }
        return best>1.15f?pick:new Vector3(float.NaN,0,0);
    }

    public static void Dress(Transform shell,ColonyRoom room)
    {
        var perimeter=ColonyArt.Group(shell,"Perimeter work bays");
        var used=new List<Vector3>();var list=Bays[room.id];
        var islands=ColonyArt.Group(shell,"Work islands");
        // Dense halls check every bay against its real footprint; other rooms keep the point-spacing rule.
        bool dense=Dense.Contains(room.id);
        var taken=dense?FixtureFootprints(shell):null;
        // Domes that house groups need multiple seats, workstations or storage aisles at full human scale.
        int repetitions=(room.rx*room.rz>270 || room.id=="H03" || room.id=="H04" || room.id=="R07")?2:1;
        for(int i=0;i<list.Length*repetitions;i++)
        {
            bool inside=i>=list.Length;
            Vector3 pos=PickBay(room,used,i,inside);if(float.IsNaN(pos.x)) break;
            used.Add(pos);var bay=ColonyArt.Group(inside?islands:perimeter,"Bay "+(i+1),pos);
            bay.localRotation=Quaternion.LookRotation(-pos);
            bool plant=room.sector==4 || room.id=="X01" || room.id=="C01";
            float width=plant?4.9f:3.1f, height=plant?3.15f:2.2f;
            float depth=plant?2.9f:2.15f;
            string asset=list[i%list.Length];
            if(asset.Contains("Bed")||asset.Contains("Bunk")){width=2.5f;depth=2.5f;}
            var size=new Vector3(width,height,depth);
            ColonyArt.Model(bay,Props+asset,Vector3.zero,0,size,System.IO.Path.GetFileNameWithoutExtension(asset));
            if(dense)
            {
                // Perimeter bays sit against the wall by design, so only doors and furniture are tested.
                var f=Footprint(shell,bay);
                if(Blocked(room,f,taken,false)){Object.DestroyImmediate(bay.gameObject);continue;}
                taken.Add(f);
            }
            if(i%2==0)
            {
                float y=Mathf.Min(height+.25f,2.85f);
                ColonyArt.Box(bay,"Lamp standard",new Vector3(0,y*.5f,-1.04f),new Vector3(.075f,y,.075f),ColonyArt.Surface("dark"),false);
                ColonyArt.Box(bay,"Lamp footing",new Vector3(0,.045f,-1.04f),new Vector3(.30f,.09f,.27f),ColonyArt.Surface("steel"),false);
                ColonyArt.Box(bay,"Cantilever",new Vector3(0,y,-.945f),new Vector3(.08f,.08f,.24f),ColonyArt.Surface("dark"),false);
                ColonyArt.Box(bay,"Task-light backplate",new Vector3(0,y,-.86f),new Vector3(1.18f,.15f,.14f),ColonyArt.Surface("dark"),false);
                ColonyArt.Box(bay,"Task-light lens",new Vector3(0,y-.035f,-.77f),new Vector3(1.05f,.065f,.04f),ColonyArt.Surface("light"),false);
                var light=ColonyArt.Group(bay,"Local task light",new Vector3(0,y-.15f,-.46f)).gameObject.AddComponent<Light>();
                light.type=LightType.Spot;light.transform.localRotation=Quaternion.Euler(48,0,0);
                light.spotAngle=94;light.innerSpotAngle=45;light.range=6.2f;light.intensity=9;
                light.color=room.sector==2?new Color(1,.83f,.64f):new Color(.87f,.93f,1);
            }
        }
        if(dense) Cluster(shell,room,taken);
    }

    // ---------------- Work clusters for the four large halls ----------------

    const string Props="Assets/Afrer_Seconds/05.Model/Props/";
    static readonly HashSet<string> Dense=new HashSet<string>{"X01","R07","W01","C01"};
    const float WallGap=1.2f, DoorGap=.9f, FixtureGap=.8f, PieceGap=.08f;

    static void Cluster(Transform shell,ColonyRoom room,List<Rect> taken)
    {
        var g=ColonyArt.Group(shell,"Work clusters");
        switch(room.id)
        {
            case "X01":
                // Each test station gets side shields, a rear support line and outer carts.
                foreach(var s in room.fixtures)
                {
                    if(s.kind!="station") continue;
                    var turn=Quaternion.Euler(0,s.yaw,0);
                    System.Func<float,float,Vector3> at=(x,z)=>s.pos+turn*new Vector3(x,0,z);
                    foreach(int side in new[]{-1,1})
                    {
                        Piece(g,shell,room,taken,"B4/BX_AcousticPartition.fbx",at(side*5.3f,.2f),s.yaw+90,new Vector3(3.2f,2.3f,.5f));
                        Piece(g,shell,room,taken,side<0?"B4/BX_TargetRecoveryTrolley.fbx":"B4/BX_SmallSupplyCart.fbx",at(side*7f,1.8f),s.yaw,new Vector3(1.3f,1.2f,.9f));
                        Piece(g,shell,room,taken,side<0?"B4/BX_EquipmentCaseRack.fbx":"B4/BX_EmergencyCart.fbx",at(side*2.6f,-4.4f),s.yaw,new Vector3(1.6f,1.7f,.8f));
                    }
                    Piece(g,shell,room,taken,"B4/BX_ShieldPowerPack.fbx",at(0,-4.6f),s.yaw,new Vector3(1.2f,1.35f,.95f));
                    Piece(g,shell,room,taken,"B4/BX_AcousticPartition.fbx",at(0,-6.4f),s.yaw,new Vector3(3.2f,2.3f,.5f));
                }
                break;
            case "R07":
                // Facing rack rows with a 1.4 m service aisle between their fronts.
                string[] racks={"B3/BS_ServerRack_1.fbx","B3/BS_ServerRack_2.fbx","B3/BS_ServerRack_1.fbx","B5/SC_NetworkRack.fbx","B3/BS_ServerRack_2.fbx","B3/BS_ArchiveUPS.fbx"};
                var rack=new Vector3(1f,2.2f,1.3f);
                foreach(var aisle in new[]{new Vector3(5,0,5.2f),new Vector3(5,0,-6.3f),new Vector3(-15,0,-6.5f)})
                {
                    float length=aisle.x<0?8:10;
                    Row(g,shell,room,taken,racks,aisle+new Vector3(0,0,-1.35f),length,0,rack,.04f);
                    Row(g,shell,room,taken,racks,aisle+new Vector3(0,0,1.35f),length,180,rack,.04f);
                }
                break;
            case "W01":
                // Group dining rows; door routes leave natural gaps through them.
                string[] dining={"B1/BL_DiningSet.fbx"};
                foreach(float z in new[]{-9.5f,-6f,-2.5f,1f,4.5f})
                    Row(g,shell,room,taken,dining,new Vector3(-19,0,z),29,0,new Vector3(2.6f,1f,2.4f),.25f);
                break;
            case "C01":
                // Operator rows on both sides of the command dais, service racks by the access display, waiting rows by the bench.
                string[] desks={"B5/SC_OperatorDesk_A.fbx","B5/SC_OperatorDesk_B.fbx"};
                string[] duty={"B5/SC_RadioDutyStation.fbx","B5/SC_IncidentReview.fbx"};
                string[] service={"B5/SC_RecorderRack.fbx","B5/SC_NetworkRack.fbx","B5/SC_UPSRack.fbx"};
                var desk=new Vector3(2.4f,1.4f,1.6f);
                Seated(Row(g,shell,room,taken,desks,new Vector3(-25,0,-9.8f),14,0,desk,.5f),g,shell,room,taken);
                Seated(Row(g,shell,room,taken,duty,new Vector3(-25,0,3.6f),14,180,desk,.5f),g,shell,room,taken);
                Row(g,shell,room,taken,service,new Vector3(24,0,1),12,-90,new Vector3(1f,2.1f,1.2f),.05f,false);
                Row(g,shell,room,taken,service,new Vector3(10,0,13.5f),10,180,new Vector3(1f,2.1f,1.2f),.05f);
                foreach(float z in new[]{-21.5f,-15f})
                    Row(g,shell,room,taken,new[]{"B5/RD_WaitingBench.fbx"},new Vector3(5,0,z),14,0,new Vector3(2.2f,1f,.8f),.6f);
                break;
        }
    }

    // Packs models end to end along +X (or +Z) using their real footprints; blocked pieces leave a gap.
    static List<GameObject> Row(Transform g,Transform shell,ColonyRoom room,List<Rect> taken,string[] assets,Vector3 start,float length,float yaw,Vector3 size,float gap,bool alongX=true)
    {
        var kept=new List<GameObject>();float cursor=0;
        for(int i=0;i<60 && cursor<length;i++)
        {
            string asset=assets[i%assets.Length];
            var go=ColonyArt.Model(g,Props+asset,start,yaw,size,System.IO.Path.GetFileNameWithoutExtension(asset));
            var f=Footprint(shell,go.transform);
            float lo=alongX?f.xMin:f.yMin, span=alongX?f.width:f.height;
            float shift=(alongX?start.x:start.z)+cursor-lo;
            var move=alongX?new Vector3(shift,0,0):new Vector3(0,0,shift);
            go.transform.localPosition+=move;f.position+=new Vector2(move.x,move.z);
            cursor+=span+gap;
            if(cursor-gap>length+.01f || Blocked(room,f,taken,true)){Object.DestroyImmediate(go);continue;}
            taken.Add(f);kept.Add(go);
        }
        return kept;
    }

    static GameObject Piece(Transform g,Transform shell,ColonyRoom room,List<Rect> taken,string asset,Vector3 pos,float yaw,Vector3 size)
    {
        var go=ColonyArt.Model(g,Props+asset,pos,yaw,size,System.IO.Path.GetFileNameWithoutExtension(asset));
        var f=Footprint(shell,go.transform);
        if(Blocked(room,f,taken,true)){Object.DestroyImmediate(go);return null;}
        taken.Add(f);return go;
    }

    // Same chair offset as ColonyEquipment desks: the operator sits on the desk's -Z side.
    static void Seated(List<GameObject> desks,Transform g,Transform shell,ColonyRoom room,List<Rect> taken)
    {
        foreach(var d in desks)
            Piece(g,shell,room,taken,"B5/SC_TaskChair.fbx",d.transform.localPosition+d.transform.localRotation*new Vector3(.25f,0,-1.35f),d.transform.localEulerAngles.y+165,new Vector3(.68f,1.12f,.72f));
    }

    static List<Rect> FixtureFootprints(Transform shell)
    {
        var list=new List<Rect>();var furnishings=shell.Find("Furnishings");
        if(furnishings) foreach(Transform t in furnishings) {var f=Footprint(shell,t);if(f.width>0)list.Add(Grow(f,FixtureGap));}
        return list;
    }

    // Shell-local XZ bounds (x,y = x,z) of every renderer under t.
    internal static Rect Footprint(Transform shell,Transform t)
    {
        bool any=false;float x0=0,x1=0,z0=0,z1=0;
        foreach(var r in t.GetComponentsInChildren<Renderer>())
        {
            var b=r.bounds;
            for(int i=0;i<4;i++)
            {
                var p=shell.InverseTransformPoint(new Vector3((i&1)==0?b.min.x:b.max.x,b.center.y,(i&2)==0?b.min.z:b.max.z));
                if(!any){x0=x1=p.x;z0=z1=p.z;any=true;}
                else{x0=Mathf.Min(x0,p.x);x1=Mathf.Max(x1,p.x);z0=Mathf.Min(z0,p.z);z1=Mathf.Max(z1,p.z);}
            }
        }
        return any?Rect.MinMaxRect(x0,z0,x1,z1):Rect.zero;
    }

    internal static Rect Grow(Rect r,float d)=>Rect.MinMaxRect(r.xMin-d,r.yMin-d,r.xMax+d,r.yMax+d);

    static float Gap(Rect r,Vector2 p)
    {
        float dx=Mathf.Max(r.xMin-p.x,0,p.x-r.xMax), dz=Mathf.Max(r.yMin-p.y,0,p.y-r.yMax);
        return Mathf.Sqrt(dx*dx+dz*dz);
    }

    // Keeps the wall margin, every door-to-centre route and spacing from furniture already placed.
    static bool Blocked(ColonyRoom room,Rect f,List<Rect> taken,bool wall)
    {
        if(wall)
        {
            var poly=Poly(room);
            foreach(var c in new[]{new Vector2(f.xMin,f.yMin),new Vector2(f.xMax,f.yMin),new Vector2(f.xMin,f.yMax),new Vector2(f.xMax,f.yMax)})
                if(!Inside(poly,c,WallGap)) return true;
        }
        foreach(var d in room.doors)
        {
            var at=new Vector2(d.at.x,d.at.z);int n=Mathf.Max(1,Mathf.CeilToInt(at.magnitude/.5f));
            for(int i=0;i<=n;i++) if(Gap(f,at*(1-(float)i/n))<d.half+DoorGap) return true;
        }
        var grown=Grow(f,PieceGap);
        foreach(var t in taken) if(t.Overlaps(grown)) return true;
        return false;
    }

    internal static Vector2[] Poly(ColonyRoom r)
    {
        if(r.outline!=null && r.outline.Length>=3) return r.outline;
        var p=new Vector2[64];
        for(int i=0;i<64;i++){var v=ColonyShell.Outline(r,i*2*Mathf.PI/64);p[i]=new Vector2(v.x,v.z);}
        return p;
    }

    // Point in polygon, and at least margin away from every edge.
    internal static bool Inside(Vector2[] poly,Vector2 p,float margin)
    {
        bool inside=false;
        for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
        {
            Vector2 a=poly[i],b=poly[j],ab=b-a;
            if((a.y>p.y)!=(b.y>p.y) && p.x<ab.x*(p.y-a.y)/ab.y+a.x) inside=!inside;
            float t=Mathf.Clamp01(Vector2.Dot(p-a,ab)/Mathf.Max(ab.sqrMagnitude,1e-6f));
            if(Vector2.Distance(p,a+ab*t)<margin) return false;
        }
        return inside;
    }
}