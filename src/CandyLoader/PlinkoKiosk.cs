using CandyLoader.Logic;
using CandyLoader.Net;
using Il2CppScheduleOne.Casino;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Interaction;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;

namespace CandyLoader;

/// <summary>
/// The Plinko kiosk in the world: a cabinet built from primitives where the admin placed it (state key
/// plinko.kiosk), the same on every player's copy. Its interaction point is a copy of a slot machine's handle
/// interaction, so it sits on the game's own interaction layer; pressing it opens the board. Nothing here is a
/// network object. Every entry point reports a failure once and leaves the F8 button as the way to the board.
/// </summary>
internal static class PlinkoKiosk
{
    private const float StandOff = 1.4f;      // how far in front of the admin the kiosk goes
    private const float RetrySeconds = 2f;    // the scene's slot machines may not be there yet

    private static PlinkoNet.Kiosk? _wanted;
    private static PlinkoNet.Kiosk? _built;
    private static GameObject? _root;
    private static float _nextTry;
    private static bool _failed;   // the last build attempt broke; cleared whenever the wanted place is set
    private static readonly List<Material> Materials = new();

    /// <summary>True when the session has a cabinet, built or about to be.</summary>
    public static bool Placed => _wanted != null;

    /// <summary>The place the session's state gives the kiosk; null for none. Building waits for Tick.</summary>
    public static void Set(PlinkoNet.Kiosk? kiosk)
    {
        _wanted = kiosk;
        _nextTry = 0f;
        _failed = false;
    }

    /// <summary>The spot a kiosk placed now would get: in front of the local player, facing them. Null without a player.</summary>
    public static PlinkoNet.Kiosk? SpotInFrontOfPlayer()
    {
        try
        {
            if (!PlayerSingleton<PlayerMovement>.InstanceExists) return null;
            var movement = PlayerSingleton<PlayerMovement>.Instance;
            var player = movement.transform;
            // The player's transform sits at the middle of the body (seen in game); the kiosk stands on the floor.
            float feet = player.position.y - PlayerMovement.DefaultCharacterControllerHeight / 2f;
            Vector3 forward = player.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return null;
            forward.Normalize();
            Vector3 at = player.position + forward * StandOff;
            at.y = feet;
            float yaw = Quaternion.LookRotation(-forward, Vector3.up).eulerAngles.y;
            int deg = ((int)MathF.Round(yaw) % 360 + 360) % 360;
            return new PlinkoNet.Kiosk((int)MathF.Round(at.x * 100f), (int)MathF.Round(at.y * 100f),
                (int)MathF.Round(at.z * 100f), deg);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("Plinko cabinet (place)", e);
            return null;
        }
    }

    /// <summary>Every frame: builds, moves or removes the kiosk so the world matches the wanted place.</summary>
    public static void Tick()
    {
        if (_wanted == null && _built == null) return; // no cabinet: nothing to ask the engine every frame
        try
        {
            bool alive = _root != null; // Unity's null: false once a scene change destroyed it
            if (!alive) _built = null;
            if (_failed && _wanted != null) return; // removal still runs after a failed build
            if (_wanted == _built) return;
            if (_wanted == null)
            {
                if (alive) UnityEngine.Object.Destroy(_root);
                DropMaterials();
                _root = null;
                _built = null;
                return;
            }
            if (Time.unscaledTime < _nextTry) return;
            _nextTry = Time.unscaledTime + RetrySeconds;

            var machines = UnityEngine.Object.FindObjectsOfType<SlotMachine>(false);
            if (machines.Length == 0) return; // not in the world yet; try again later
            if (alive) UnityEngine.Object.Destroy(_root);
            DropMaterials();
            _root = null;
            _root = Build(_wanted, machines[0]);
            _built = _wanted;
            Melon<CandyLoaderMod>.Logger.Msg("Plinko cabinet placed.");
        }
        catch (Exception e)
        {
            _failed = true;
            NetRuntime.ErrorOnce("Plinko cabinet", e);
            try
            {
                if (_root != null) UnityEngine.Object.Destroy(_root);
            }
            catch (Exception)
            {
                // nothing more to do: the board stays reachable from F8
            }
            _root = null;
        }
    }

    private static GameObject Build(PlinkoNet.Kiosk kiosk, SlotMachine machine)
    {
        var root = new GameObject("CandyLoader Plinko");
        root.transform.position = new Vector3(kiosk.X / 100f, kiosk.Y / 100f, kiosk.Z / 100f);
        root.transform.rotation = Quaternion.Euler(0f, kiosk.Yaw, 0f);

        try
        {
        Material? source = null;
        var renderer = machine.GetComponentInChildren<MeshRenderer>();
        if (renderer != null) source = renderer.sharedMaterial;

        // Local +Z is the front, the side the player stands on.
        Part(root, source, new Vector3(0f, 0.95f, 0f), new Vector3(0.9f, 1.9f, 0.45f), Vector3.zero, new Color(0.10f, 0.25f, 0.12f));
        Part(root, source, new Vector3(0f, 1.25f, 0.24f), new Vector3(0.74f, 0.95f, 0.04f), Vector3.zero, new Color(0.03f, 0.03f, 0.05f));
        Part(root, source, new Vector3(0f, 0.72f, 0.30f), new Vector3(0.74f, 0.08f, 0.14f), Vector3.zero, new Color(0.85f, 0.70f, 0.10f));
        Part(root, source, new Vector3(0f, 1.98f, 0.02f), new Vector3(0.96f, 0.16f, 0.50f), Vector3.zero, new Color(0.85f, 0.70f, 0.10f));
        // Pegs on the dark panel, in the board's triangle.
        for (int r = 0; r < 6; r++)
            for (int k = 0; k <= r; k++)
                Part(root, source, new Vector3((k - r / 2f) * 0.10f, 1.62f - r * 0.13f, 0.27f),
                    new Vector3(0.035f, 0.035f, 0.035f), Vector3.zero, Color.white, PrimitiveType.Sphere);

            AddInteraction(root, machine);
            return root;
        }
        catch (Exception)
        {
            // Nothing half-built may stay in the world: no one would hold a reference to remove it.
            UnityEngine.Object.Destroy(root);
            DropMaterials();
            throw;
        }
    }

    private static void DropMaterials()
    {
        foreach (var m in Materials)
        {
            try
            {
                if (m != null) UnityEngine.Object.Destroy(m);
            }
            catch (Exception)
            {
                // already gone with its scene
            }
        }
        Materials.Clear();
    }

    private static void Part(GameObject root, Material? source, Vector3 at, Vector3 size, Vector3 euler, Color color,
        PrimitiveType shape = PrimitiveType.Cube)
    {
        var part = GameObject.CreatePrimitive(shape);
        part.name = "part";
        part.transform.SetParent(root.transform, false);
        part.transform.localPosition = at;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = size;
        var renderer = part.GetComponent<MeshRenderer>();
        if (renderer == null || source == null) return;
        var material = new Material(source);
        Materials.Add(material);
        material.mainTexture = null;
        material.color = color;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", null);
        renderer.material = material;
    }

    private static void AddInteraction(GameObject root, SlotMachine machine)
    {
        var original = machine.HandleIntObj;
        if (original == null) throw new InvalidOperationException("slot machine lever unavailable");
        var copy = UnityEngine.Object.Instantiate(original.gameObject);
        copy.transform.SetParent(root.transform, false); // first: from here on the root's removal takes the copy along
        copy.name = "interaction";
        foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        copy.transform.localPosition = new Vector3(0f, 1.0f, 0.36f);
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;

        // The handle's own collider is lever-sized: it is replaced by one box over the kiosk's whole front.
        var old = copy.GetComponentsInChildren<Collider>(true);
        string oldKind = old.Length > 0 ? old[0].GetIl2CppType().Name : "yok";
        foreach (var c in old) c.enabled = false;
        var box = copy.AddComponent<BoxCollider>();
        box.isTrigger = old.Length > 0 && old[0].isTrigger;
        box.center = Vector3.zero;
        box.size = new Vector3(0.9f, 1.9f, 0.3f);
        Melon<CandyLoaderMod>.Logger.Msg($"Plinko cabinet interaction: layer {copy.layer}, previous collider {oldKind} ({old.Length}), trigger {box.isTrigger}");

        var point = copy.GetComponent<InteractableObject>()
            ?? throw new InvalidOperationException("interaction point could not be copied");
        // Fresh events: nothing of the slot machine's own wiring comes along.
        point.onHovered = new UnityEvent();
        point.onInteractEnd = new UnityEvent();
        var pressed = new UnityEvent();
        pressed.AddListener((UnityAction)(Action)OnPressed);
        point.onInteractStart = pressed;
        point.MaxInteractionRange = 3f;
        point.displayLocationCollider = box;
        point.LimitInteractionAngle = false;
        point.SetMessage("Play Plinko");
        point.SetInteractableState(InteractableObject.EInteractableState.Default);
        copy.SetActive(true);
    }

    private static void OnPressed()
    {
        try
        {
            PlinkoBoard.Open();
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("Plinko cabinet (open)", e);
        }
    }
}
