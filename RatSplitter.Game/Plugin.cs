using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace RatSplitter.Game;

[BepInPlugin("org.dresswithpockets.aratslife.autosplitter", "RatSplitter", PluginInfo.PLUGIN_VERSION)]
public sealed class Plugin : BaseUnityPlugin
{
    private sealed record SceneExit(int FromGlobalId, int FromLocalId, string Scene);
    private sealed record LocalExit(int FromGlobalId, int FromLocalId, int To, string Scene);

    private sealed record DialogueItem(string Name, DialoguePhrase[] Phrases, string[] CustomValues,
        DialogueCollectible? Collectible);

    private sealed record DialoguePhrase(string KeyCode);

    private sealed record DialogueCollectible(string Type, DialogueItem? Description);

    private static readonly HashSet<LocalExit> LocalExits = new();
    private static readonly HashSet<SceneExit> SceneExits = new();
    private static readonly HashSet<DialogueItem> DialogueItems = new();

    internal static ManualLogSource? _logger;
    private static Harmony? _harmony;
    private static LiveSplitClient? _client;
    private Coroutine? _serverRoutine;
    
    private static ConfigEntry<string> _liveSplitAddress = null!;
    private static ConfigEntry<int> _liveSplitPort = null!;
    private static ConfigEntry<bool> _initGameTime = null!;
    private static ConfigEntry<string> _resetOnLevel = null!;
    private static ConfigEntry<bool> _splitOnIntroQuote = null!;
    private static ConfigEntry<SplitInfo> _splitInfo = null!;
    private static ConfigEntry<bool> _autoClickDialogue = null!;
    
    private static bool _gameTimePaused;
    private static int _currentSplitIndex;

    private static readonly FieldInfo RatMovementField =
        typeof(GameManager).GetField("_ratMovement", BindingFlags.Instance | BindingFlags.NonPublic);

    private static RatMovement RatMovement => (RatMovement)RatMovementField.GetValue(GameManager.instance);

    private void Awake()
    {
        _logger = Logger;
        
        SplitInfo.AddConverters();

        _liveSplitAddress = Config.Bind("LiveSplit", "Address", "localhost", "The LiveSplit server address to use.");
        _liveSplitPort = Config.Bind("LiveSplit", "Port", 16834, "The LiveSplit Server port to use.");
        _initGameTime = Config.Bind("LiveSplit", "UseGameTime", true,
            "Whether or not to send game time info to LiveSplit.");
        
        _resetOnLevel = Config.Bind("Splits", "ResetOnLevels", "01_Title_level",
            "Semicolon-separated list of levels to reset the timer on.");
        _splitOnIntroQuote = Config.Bind("Splits", "OnIntroQuotePassed", true,
            "Split when the player passes the intro quote");
        _splitInfo = Config.Bind("Splits",
            "Splits",
            new SplitInfo(Array.Empty<Split>()),
            "The sequence of splits to fire splits on");

        _autoClickDialogue = Config.Bind("Dialogue", "AutoClick", true,
            "If true, will skip through dialogue as if using an auto-clicker.");

        foreach (var split in _splitInfo.Value.Splits)
            Logger.LogInfo(split.ToString());

        _client = new LiveSplitClient(_liveSplitAddress.Value, _liveSplitPort.Value);
        try
        {
            Logger.LogInfo("LiveSplit Server Connecting...");
            _client.Connect();
            _client.InitGameTime();
            Logger.LogInfo("LiveSplit Server Connected");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception);
            Logger.LogInfo("Could not connect to LiveSplit server.");
        }
        
        try
        {
            Logger.LogInfo("Applying Harmony Patches");
            _harmony = Harmony.CreateAndPatchAll(typeof(Plugin));
        }
        catch (Exception exception)
        {
            Logger.LogError(exception);
            Logger.LogInfo("Could not apply Harmony patches.");
        }

        Logger.LogInfo($"Plugin {PluginInfo.PLUGIN_NAME} is loaded!");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.L))
        {
            Logger.LogInfo($"Has GameManager: {(bool)GameManager.instance}");
            Logger.LogInfo($"Has DialogueManager: {(bool)GameManager.instance.generalDialogueManager}");
            Logger.LogInfo($"Is Dialoguing: {RatMovement.dialoguing}");
        }
        if (GameManager.instance && _autoClickDialogue.Value && RatMovement.dialoguing)
        {
            var keyboard = InputSystem.GetDevice<Keyboard>();
            PressAndRelease(keyboard.eKey);
        }
        
        if (Input.GetKeyDown(KeyCode.F5))
            Config.Reload();
        
        if (_resetOnLevel.Value.Split(';').Contains(SceneManager.GetActiveScene().name))
        {
            if (_client?.Connected ?? false)
                _client.Reset();
            _currentSplitIndex = 0;
        }
        else
        {
            if (!_gameTimePaused && LevelManager.instance != null && LevelManager.instance.loading)
                TryPauseGameTime();
            else if (_gameTimePaused && LevelManager.instance != null && !LevelManager.instance.loading)
                TryUnPauseGameTime();
        }
    }

    private void OnDestroy()
    {
        if (_serverRoutine != null)
            StopCoroutine(_serverRoutine);

        File.WriteAllLines("local_exits.txt", LocalExits.Select(r => r.ToString()));
        File.WriteAllLines("scene_exits.txt", SceneExits.Select(r => r.ToString()));
        File.WriteAllLines("dialogue_items.txt", DialogueItems.Select(d => d.ToString()));
        
        _client?.Dispose();
        _harmony?.UnpatchSelf();
    }

    private void PressAndRelease(ButtonControl control, double time = -1, double timeOffset = 0)
    {
        Set(control, 1f, time, timeOffset, true);
        Set(control, 0f, time, timeOffset, false);
    }

    private void Set<TValue>(InputControl<TValue> control, TValue state, double time = -1, double timeOffset = 0, bool queueEventOnly = false)
        where TValue : struct
    {
        using var _ = DeltaStateEvent.From(control, out var eventPtr);
        eventPtr.time = (time >= 0 ? time : InputState.currentTime) + timeOffset;
        control.WriteValueIntoEvent(state, eventPtr);
        InputSystem.QueueEvent(eventPtr);
        if (!queueEventOnly)
            InputSystem.Update();
    }

    private static DialogueItem? DialogueToRecord(Dialogue dialogue)
    {
        if (dialogue == null)
            return null;
        
        var phrases = dialogue.phrases.Select(p => new DialoguePhrase(p.keycode)).ToArray();
        var collectible = dialogue.collectibleForTransaction == null
            ? null
            : new DialogueCollectible(dialogue.collectibleForTransaction.type,
                DialogueToRecord(dialogue.collectibleForTransaction.description));
        return new DialogueItem(dialogue.ToString(), phrases, dialogue.costumValues, collectible);
    }

    private static void StartOrSplit()
    {
        _logger?.LogInfo("\tSPLITTING!");
        if (_client?.Connected ?? false)
            _client.StartOrSplit();

        _currentSplitIndex += 1;
    }

    private static void HandleExitLocalSplit(string levelName, int fromId, int toId)
    {
        _logger?.LogInfo($"HandleExitLocalSplit: {levelName}, {fromId}, {toId}");
        if (_splitInfo.Value.Splits.Length == 0 || _currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.LocalExit)
            return;

        var localExit = currentSplit.LocalExit;
        Debug.Assert(localExit != null);
        
        _logger?.LogInfo($"\tTesting against: {localExit}\n");
        if (localExit!.LevelName != levelName || localExit.FromExitId != fromId || localExit.ToExitId != toId)
            return;
        
        StartOrSplit();
    }

    private static void HandleExitGlobalSplit(string levelName, int globalId)
    {
        _logger?.LogInfo($"HandleExitGlobalSplit: {levelName}, {globalId}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.GlobalExit)
            return;

        var globalExit = currentSplit.GlobalExit;
        Debug.Assert(globalExit != null);

        _logger?.LogInfo($"\tTesting against: {globalExit}\n");
        if (globalExit!.LevelName != levelName || globalExit.GlobalExitId != globalId)
            return;
        
        StartOrSplit();
    }

    private static void HandleCollectibleSplit(Collectible collectible)
    {
        _logger?.LogInfo($"HandleCollectibleSplit: {collectible.name}, {collectible.type}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (collectible.type is "Yum" or "Cheese")
        {
            if (currentSplit.SplitType != SplitType.Collectible)
                return;
            
            _logger?.LogInfo($"\tTesting against: {currentSplit.Value} == {collectible.type} (Collectible)");
            if (currentSplit.Value == collectible.type)
                StartOrSplit();
            
            return;
        }
        
        _logger?.LogInfo($"\tTesting against: {currentSplit.Value} (Unique)");
        if (currentSplit.SplitType != SplitType.UniqueCollectible)
            return;
        
        if (currentSplit.Value != collectible.name)
            return;
        
        StartOrSplit();
    }

    private static void HandleEquipmentSplit(Equipement equipment)
    {
        _logger?.LogInfo($"HandleEquipmentSplit: {equipment.name}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.Equipment)
            return;
        
        _logger?.LogInfo($"\tTesting against: {currentSplit.Value}");
        if (currentSplit.Value != equipment.name)
            return;
        
        StartOrSplit();
    }

    private static void HandleEventSplit(EventInstance @event)
    {
        _logger?.LogInfo($"HandleEventSplit: {@event.name}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.Event)
            return;
        
        _logger?.LogInfo($"\tTesting against: {currentSplit.Value}");
        if (currentSplit.Value != @event.name)
            return;
        
        StartOrSplit();
    }

    private static void HandleDialogueSplit(Dialogue dialogue)
    {
        _logger?.LogInfo($"HandleDialogueSplit: {dialogue.name}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.Dialogue)
            return;
        
        _logger?.LogInfo($"\tTesting against: {currentSplit.Value}");
        if (currentSplit.Value != dialogue.name)
            return;
        
        StartOrSplit();
    }

    private static void HandleScentSplit(ScentAsset scentAsset)
    {
        _logger?.LogInfo($"HandleScentSplit: {scentAsset.name}");
        if (_currentSplitIndex >= _splitInfo.Value.Splits.Length)
            return;

        var currentSplit = _splitInfo.Value.Splits[_currentSplitIndex];
        if (currentSplit.SplitType != SplitType.Scent)
            return;

        _logger?.LogInfo($"\tTesting against: {currentSplit.Value}");
        if (currentSplit.Value != scentAsset.name)
            return;
        
        StartOrSplit();
    }

    private static string GetLocalExitName(int fromId, int toId, string sceneName)
        => $"{sceneName}:{fromId}:{toId}";

    private static string GetGlobalExitName(int globalId, string sceneName)
        => $"{sceneName}:{globalId}";

    private static void ExitingLocal(int fromGlobalId, int fromLocalId, int toId)
    {
        var sceneName = SceneManager.GetActiveScene().name;
        var localExit = new LocalExit(fromGlobalId, fromLocalId, toId, sceneName);
        _logger?.LogInfo($"Exiting Local: {localExit}");
        LocalExits.Add(localExit);

        HandleExitLocalSplit(sceneName, fromLocalId, toId);
    }

    private static void ExitingScene(int fromGlobalId, int fromLocalId, string scene)
    {
        var sceneExit = new SceneExit(fromGlobalId, fromLocalId, scene);
        _logger?.LogInfo($"Exiting Scene: {sceneExit}");
        SceneExits.Add(sceneExit);

        HandleExitGlobalSplit(scene, fromGlobalId);
    }

    [HarmonyPatch(typeof(AnimateIntroText), "LoadSceneCoroutine")]
    [HarmonyPrefix]
    private static bool EmitIntroCompleted()
    {
        _logger?.LogInfo("Publishing StartTimer");
        if (_splitOnIntroQuote.Value && (_client?.Connected ?? false))
            _client.StartOrSplit();

        return true;
    }

    [HarmonyPatch(typeof(Exit), "TriggerExit")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreTriggerExit(Exit __instance)
    {
        if (__instance.horraire && !__instance.CestOuvert())
            return true;

        if (__instance.localMode)
            ExitingLocal(__instance.globalID, __instance.localID, __instance.destinationID);
        else if (!LevelManager.instance.exitingLevel)
            ExitingScene(__instance.globalID, __instance.localID, __instance.goToThisLevel);

        return true;
    }

    [HarmonyPatch(typeof(Exit), "TestCollision")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreTestCollisionExit(GameObject other, Exit __instance, float ____safetyDelay)
    {
        if (!__instance.collisionMode || !LevelManager.instance.canExit || other.tag != "Player" ||
            !(other.GetComponent<RatMovement>() != null) ||
            other.GetComponent<RatMovement>().teleporting || ____safetyDelay <= 1.0)
            return true;

        if (__instance.localMode)
            ExitingLocal(__instance.globalID, __instance.localID, __instance.destinationID);
        else if (!LevelManager.instance.exitingLevel)
            ExitingScene(__instance.globalID, __instance.localID, __instance.goToThisLevel);

        return true;
    }
    
    [HarmonyPatch(typeof(DialogueManager), "StartDialogue")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreTestCollisionExit(Dialogue _dialogue)
    {
        var dialogueName = _dialogue.ToString();
        dialogueName = dialogueName.Substring(0, dialogueName.Length - " (Dialogue)".Length);
        _logger?.LogInfo($"Starting dialogue: {dialogueName}");
        var result = DialogueToRecord(_dialogue);
        if (result != null)
            DialogueItems.Add(result);
        
        HandleDialogueSplit(_dialogue);

        return true;
    }

    // EventInstance HandleEvents if name == event
    [HarmonyPatch(typeof(EventInstance), "HandleEvents")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreHandleEvents(float _eventDelay, EventInstance __instance)
    {
        _logger?.LogInfo($"Handling event instance: {__instance.name}");
        HandleEventSplit(__instance);

        return true;
    }
    
    // EconomyManager.GiveEquipementToPlayer if ToString == item
    [HarmonyPatch(typeof(EconomyManager), "GiveEquipementToPlayer")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreGiveEquipment(Equipement _equip)
    {
        var equipmentName = _equip.ToString();
        equipmentName = equipmentName.Substring(0, equipmentName.Length - " (Equipement)".Length);
        _logger?.LogInfo($"Handling give equipment: {_equip}");
        
        HandleEquipmentSplit(_equip);
        return true;
    }

    [HarmonyPatch(typeof(Inventaire), "AddCollectible")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreGiveCollectible(Collectible _collectible)
    {
        var collectibleName = GetScriptableObjectName(_collectible);
        _logger?.LogInfo($"Handling add collectible: {collectibleName}");

        HandleCollectibleSplit(_collectible);
        return true;
    }
    
    // AddCollectible
    
    // GiveScentToPlayer
    [HarmonyPatch(typeof(EconomyManager), "GiveScentToPlayer")]
    [HarmonyPrefix]
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    private static bool PreGiveScent(ScentAsset _scent)
    {
        var collectibleName = GetScriptableObjectName(_scent);
        _logger?.LogInfo($"Handling give collectible: {collectibleName}");

        HandleScentSplit(_scent);
        return true;
    }

    private static string GetScriptableObjectName<T>(T item) where T : ScriptableObject
    {
        var name = item.ToString();
        var postfixLength = typeof(T).Name.Length + 3;
        return name.Substring(0, name.Length - postfixLength);
    }

    private static IEnumerator TriggerSplitAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (_client?.Connected ?? false)
            _client.StartOrSplit();
    }

    private void TryPauseGameTime()
    {
        if (_initGameTime.Value && !_gameTimePaused && (_client?.Connected ?? false))
        {
            _client.PauseGameTime();
            _gameTimePaused = true;
        }
    }

    private void TryUnPauseGameTime()
    {
        if (_initGameTime.Value && _gameTimePaused && (_client?.Connected ?? false))
        {
            _client.UnPauseGameTime();
            _gameTimePaused = false;
        }
    }
}