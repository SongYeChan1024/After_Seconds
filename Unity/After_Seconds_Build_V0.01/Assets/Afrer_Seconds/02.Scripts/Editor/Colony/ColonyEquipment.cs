using System.Collections.Generic;
using UnityEngine;

// The order in each room follows its fixture schedule in the approved plan.
public static class ColonyEquipment
{
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    static readonly Dictionary<string,string[]> Models = new Dictionary<string,string[]>
    {
        { "X01", new[] { "B4/BF_ReactionBooth.fbx", "B4/BF_ShieldTestCell.fbx", "B4/LB_AdaptiveTargetArray.fbx", "B4/BX_ObservationBooth.fbx", "B4/BX_EscortBench.fbx" } },
        { "R01", new[] { "B5/SF_TransferNurseDesk.fbx", "B5/RD_PersonalLocker.fbx", "B4/BF_RecordRack.fbx" } },
        { "R02", new[] { "B4/LB_MetrologyIsland.fbx", "B4/BF_AnalysisBench.fbx", "B4/BF_InterpretationWall.fbx", "B5/CP_ReagentShelf.fbx", "B5/ID_SlideScanner.fbx" } },
        { "R03", new[] { "B4/BF_CustodyTransferHatch.fbx", "B3/BR_B3_LoadedTransferCart.fbx", "B3/BR_B3_SealingKit.fbx" } },
        { "R04", new[] { "B3/BS_SampleRack_1.fbx", "B3/BS_SampleRack_2.fbx", "B3/BS_SampleRack_3.fbx", "B3/B3_CryogenicDewar.fbx", "B5/CP_PPEStation.fbx" } },
        { "R05", new[] { "B4/BF_InterpretationWall.fbx", "B4/BX_DualReviewStation.fbx", "B5/RD_WaitingBench.fbx" } },
        { "R06", new[] { "B4/LB_RecordWorkstation.fbx", "B4/BF_ResearchDesk.fbx", "B4/BF_RecordRack.fbx", "B3/BS_AccessionBench.fbx" } },
        { "R07", new[] { "B3/BS_ServerRack_1.fbx", "B3/BS_ServerRack_2.fbx", "B2/BM_VentilationFan.fbx", "B5/SC_OperatorDesk_B.fbx" } },
        { "R08", new[] { "B5/SF_ArchiveCaseRack.fbx", "B5/SC_RecordArchive.fbx", "B5/RD_SealedSupplyCrates.fbx", "B4/BF_ResearchDesk.fbx" } },
        { "R09", new[] { "B1/BL_ConferenceTable.fbx", "B1/BL_PresentationBoard.fbx", "B5/SF_TaskChair.fbx" } },
        { "C01", new[] { "B4/BF_GlazedDivider.fbx", "B5/SF_CentralOperatorDesk.fbx", "B5/SF_CentralVideoWall.fbx", "B5/RD_WaitingBench.fbx" } },
        { "C02", new[] { "B5/SR_CredentialStation.fbx", "1F/F1_BarrierPedestal.fbx", "B5/SR_EvidenceCabinet.fbx", "B4/BX_ScreenedEntry.fbx" } },
        { "C03", new[] { "B5/SC_GearLockers.fbx", "B5/SF_DeconChangeBench.fbx", "B5/RD_LivingDesk.fbx", "B1/BL_LoungeSofa.fbx" } },
        { "C04", new[] { "B5/SC_NetworkRack.fbx", "B5/SC_RadioDutyStation.fbx", "B5/SR_ShiftEquipment.fbx", "B2/BM_VentilationFan.fbx" } },
        { "C05", new[] { "1F/F1_InspectionCounter.fbx", "B4/BX_EquipmentCaseRack.fbx", "B5/SR_ShiftEquipment.fbx", "Common/SD_Case_SageBlocks.prefab" } },
        { "C06", new[] { "B5/SC_VideoWall.fbx", "B5/SC_OperatorDesk_A.fbx", "B5/RD_CentralOperatorDesk.fbx", "B1/BL_PresentationBoard.fbx" } },
        { "P01", new[] { "B5/RD_ReceivingIsland.fbx", "B5/OD_PalletTruck.fbx", "1F/F1_CrateLoad_B.fbx", "1F/F1_ConveyorLong.fbx" } },
        { "P02", new[] { "B5/OD_WarehouseRack_0.fbx", "B5/OD_WarehouseRack_3.fbx", "B5/OD_PalletLoad_0.fbx", "1F/F1_PalletJack.fbx" } },
        { "P03", new[] { "B5/RD_ColdStorage.fbx", "B5/OD_WarehouseRack_1.fbx", "1F/F1_CrateLoad_A.fbx", "B5/RD_DoubleWashSink.fbx" } },
        { "P04", new[] { "B2/BC_MaintenanceBench.fbx", "B2/BM_MechanicalSparesRack.fbx", "B2/BR_PartsCradle.fbx", "B2/BC_ToolTrolley.fbx" } },
        { "P05", new[] { "B2/B2_EmergencyGenerator.fbx", "B2/BM_PowerTransformer.fbx", "B5/RD_ElectricalSwitchgear.fbx", "B2/BC_PumpDriveCabinet.fbx" } },
        { "P06", new[] { "B5/SC_UPSRack.fbx", "B3/BS_ArchiveUPS.fbx", "B3/BS_ZoneLightingPanel.fbx", "1F/FD_OfficeChair.fbx" } },
        { "P07", new[] { "B2/BM_SealedProcessTank.fbx", "B5/RD_TwinCoolingPump.fbx", "B2/BN_ServiceManifold.fbx", "B5/SF_SanitaryBasin.fbx" } },
        { "P08", new[] { "B2/BM_VentilationFan.fbx", "B2/BM_AirFilterSkid.fbx", "B3/BS_FilterBank.fbx", "B2/BN_AirPlenum.fbx" } },
        { "P09", new[] { "B4/BX_EquipmentWashStation.fbx", "1F/F1_ConveyorShort.fbx", "B3/BR_B3_SterileTrayRack.fbx", "B5/SF_LinenReturnCart.fbx" } },
        { "P10", new[] { "Common/P07_SealedWasteBin.prefab", "B3/BS_SealedWasteStation.fbx", "B4/LB_RecordWorkstation.fbx", "Common/P09_LaboratoryTrolley.prefab" } },
        { "Pickup_ResearchNotebook", new[] { "B1/Pickup_ResearchNotebook.fbx" } },
        { "Pickup_Clipboard", new[] { "B4/Pickup_Clipboard.fbx" } },
        { "Pickup_MetalCup", new[] { "B5/Pickup_MetalCup.fbx" } },
        { "Pickup_Wrench", new[] { "B2/Pickup_Wrench.fbx" } },
        { "SC_TaskChair", new[] { "B5/SC_TaskChair.fbx" } },
        { "Pickup_HandMeter", new[] { "B4/Pickup_HandMeter.fbx" } },
        { "Pickup_SealTape", new[] { "B3/Pickup_SealTape.fbx" } },
        { "SC_IncidentReview", new[] { "B5/SC_IncidentReview.fbx" } },
    };

    static Vector3 Envelope(string room,string kind)
    {
        if(room=="X01" && kind=="station") return new Vector3(5.8f,3.8f,4.4f);
        return kind switch
        {
            "station" => new Vector3(3.8f,2.7f,2.4f), "platform"=>new Vector3(4.2f,2.6f,3),
            "bench" => new Vector3(2.8f,1.45f,1.05f), "locker"=>new Vector3(3.2f,2.1f,1.3f),
            "desk" => new Vector3(3.1f,1.68f,1.6f), "table"=>new Vector3(3.6f,1.12f,2.4f),
            "screen"=>new Vector3(4.5f,2.5f,1.1f), "shelf"=>new Vector3(3.7f,2.4f,1.65f),
            "rack"=>new Vector3(3.2f,2.55f,1.6f), "console"=>new Vector3(2.8f,2.1f,1.65f),
            "cart"=>new Vector3(1.8f,1.55f,1.48f), "crate"=>new Vector3(2.1f,1.65f,1.65f),
            "fan"=>new Vector3(4,3.2f,2.8f), "vat"=>new Vector3(4.2f,3.7f,3.2f),
            "pump"=>new Vector3(4,2.7f,2.8f), "generator"=>new Vector3(6.5f,3.4f,3.8f),
            "battery"=>new Vector3(4.5f,2.65f,1.8f), "window"=>new Vector3(5.3f,2.6f,1.4f),
            "conveyor"=>new Vector3(4.5f,1.15f,2), "sink"=>new Vector3(2.7f,1.4f,1.15f),
            _=>new Vector3(2.5f,2.1f,1.9f)
        };
    }

    static GameObject Detail(Transform a,string model,Vector3 floor,float yaw,Vector3 size)
        =>ColonyArt.Model(a,Props+Models[model][0],floor,yaw,size,model);

    // Each booth has a different silhouette from the approach: timing cart, shield supply, target gantry.
    static void DressTrial(Transform anchor, int index)
    {
        switch (index)
        {
            case 0:
                ColonyArt.Model(anchor, Props + "B4/BO_SynchronizationCart.fbx", new Vector3(-3.4f, 0, -.65f),
                    18, new Vector3(1.1f, 1.45f, .85f), "Reaction timing cart");
                ColonyArt.Model(anchor, Props + "B4/BO_CalibrationTarget.fbx", new Vector3(2.95f, 0, .65f),
                    -24, new Vector3(.95f, 1.62f, .72f), "Reaction reference target");
                break;
            case 1:
                ColonyArt.Model(anchor, Props + "B4/BX_ShieldPowerPack.fbx", new Vector3(-3.3f, 0, .32f),
                    10, new Vector3(1.2f, 1.35f, .95f), "Shield cell supply");
                ColonyArt.Model(anchor, Props + "B4/LB_AcquisitionCart.fbx", new Vector3(3.48f, 0, .3f),
                    -18, new Vector3(1.35f, 1.55f, 1.02f), "Trial recording cart");
                break;
            case 2:
                ColonyArt.Model(anchor, Props + "B4/LB_PrecisionPlatform.fbx", new Vector3(0, 0, -3.15f),
                    0, new Vector3(2.2f, .45f, 1.45f), "Subject standing mark");
                ColonyArt.Model(anchor, Props + "B4/BO_OpticalTrackingCamera.fbx", new Vector3(-3.12f, 0, -.7f),
                    22, new Vector3(1.05f, 1.65f, 1f), "Target motion recorder");
                break;
        }
    }

    static void DressControl(Transform anchor, string kind)
    {
        if (kind == "window")
        {
            // Splayed observation panes meet the central pane; their outside ends turn toward the desks.
            foreach (int side in new[] { -1, 1 })
                ColonyArt.Model(anchor, Props + "B4/BF_GlazedDivider.fbx", new Vector3(side * 2.61f, 0, .65f),
                    side * -28, Envelope("C01", "window"), "Observation window return");
            ColonyArt.Model(anchor, Props + "B4/BO_TrialControlConsole.fbx", new Vector3(0, 0, 1.62f),
                180, new Vector3(2.1f, 1.35f, .95f), "Window duty console");
        }
        else if (kind == "platform")
        {
            // Leave the deck's centre and front approach treads open.
            foreach (int side in new[] { -1, 1 })
                ColonyArt.Model(anchor, Props + "B5/SC_TaskChair.fbx", new Vector3(side * 1.05f, .56f, -.9f),
                    side * 12, new Vector3(.61f, 1.08f, .64f), "Command operator chair");
        }
    }

    static void DressServerService(Transform anchor, int index)
    {
        if (index == 1)
        {
            ColonyArt.Model(anchor, Props + "B3/BS_ArchiveUPS.fbx", new Vector3(2.25f, 0, .42f),
                0, new Vector3(.94f, 1.48f, 1.05f), "Archive backup unit");
            ColonyArt.Model(anchor, Props + "B4/Props_MaintenanceToolCart.fbx", new Vector3(-2.2f, 0, .9f),
                -20, new Vector3(1.25f, 1.12f, .82f), "Server service trolley");
        }
    }

    static void Platform(Transform a, float width, float depth,float h)
    {
        ColonyArt.Box(a,"Grated work deck",Vector3.up*h*.5f,new Vector3(width,h,depth),ColonyArt.Surface("wallsteel"));
        float rise=h/4;
        for(int i=0;i<4;i++)
        {
            float height=rise*(i+1);
            ColonyArt.Box(a,"Approach tread",new Vector3(0,height*.5f,-depth*.5f-(3.5f-i)*.34f),new Vector3(1.45f,height,.35f),ColonyArt.Surface("dark"));
        }
        foreach(float x in new[]{-width*.5f+.06f,width*.5f-.06f})
        {
            foreach(float z in new[]{-depth*.47f,0,depth*.47f})
                ColonyArt.Box(a,"Stanchion",new Vector3(x,h+.48f,z),new Vector3(.045f,.96f,.045f),ColonyArt.Surface("steel"));
            foreach(float y in new[]{.48f,.94f})
                ColonyArt.Box(a,"Safety rail",new Vector3(x,h+y,0),new Vector3(.055f,.06f,depth),ColonyArt.Surface("brass"));
        }
    }

    public static void Furnish(string room,string kind,string label,int index,Transform anchor)
    {
        Vector3 size=Envelope(room,kind), floor=Vector3.zero;
        bool wide=(room=="X01" && kind=="platform") || (room=="C01" && kind=="platform");
        bool workDeck=wide || (kind=="platform" && (room=="C02" || room=="P05" || room=="P07"));
        if(workDeck)
        {
            float w=wide?5.6f:3.4f, depth=wide?3.6f:2.65f, h=wide?.56f:.32f;
            Platform(anchor,w,depth,h);
            floor=new Vector3(0,h,depth*.19f); size=wide?new Vector3(3.7f,2.4f,1.9f):new Vector3(1.65f,1.65f,1.15f);
        }
        if (room == "C01" && kind == "platform") size = new Vector3(3.1f, 1.9f, 1.85f);
        ColonyArt.Model(anchor,Props+Models[room][index],floor,0,size,label);
        if (room == "X01" && kind == "station") DressTrial(anchor, index);
        if (room == "C01") DressControl(anchor, kind);
        if (room == "R07") DressServerService(anchor, index);
        if(kind=="desk" || (kind=="console" && (room.StartsWith("C") || room.StartsWith("R"))))
            Detail(anchor,"SC_TaskChair",new Vector3(.25f,0,-1.08f),165,new Vector3(.68f,1.12f,.72f));
        if(kind=="desk" || (kind=="table" && room!="R09"))
        {
            // A separate document ledge has a known height even on desks with integral monitors.
            float x=1.14f;
            ColonyArt.Box(anchor,"Return shelf",new Vector3(x,.69f,.20f),new Vector3(.72f,.045f,.58f),ColonyArt.Surface("coat"));
            foreach(float dx in new[]{-.26f,.26f})
                ColonyArt.Box(anchor,"Shelf foot",new Vector3(x+dx,.335f,.20f),new Vector3(.04f,.67f,.39f),ColonyArt.Surface("steel"),false);
            Detail(anchor,room.StartsWith("R")?"Pickup_ResearchNotebook":"Pickup_Clipboard",new Vector3(x-.09f,.714f,.21f),12,new Vector3(.28f,.08f,.32f));
            Detail(anchor,"Pickup_MetalCup",new Vector3(x+.19f,.714f,.19f),0,new Vector3(.11f,.13f,.12f));
        }
    }
}
