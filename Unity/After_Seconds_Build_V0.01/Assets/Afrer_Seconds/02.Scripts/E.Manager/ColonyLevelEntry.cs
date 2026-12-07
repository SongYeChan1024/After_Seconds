using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ColonyLevelEntry : MonoBehaviour
{
    public static readonly string[] Scenes = { "SubjectHabitat", "ResearchArchive", "StaffQuarters", "SecurityHub", "LogisticsPlant", "FactoryExterior" };
    public GameObject playerRig;
    public Transform arrival;

    public static bool IsSector(string sceneName) => Array.IndexOf(Scenes, sceneName) >= 0;

    public static AsyncOperation LoadSector(string sceneName)
    {
        if (!IsSector(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("Colony sector is unavailable in the active build: " + sceneName);
            return null;
        }
        return SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
    }

    void Start()
    {
        if (ColonyTravel.Player) return;
        var rig=Instantiate(playerRig,arrival.position,arrival.rotation);
        var session=rig.AddComponent<ColonyTravel>();
        session.PlaceAt(arrival.position);
    }
}
