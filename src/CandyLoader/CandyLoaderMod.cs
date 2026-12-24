using CandyLoader;
using CandyLoader.Modules;
using CandyLoader.Net;
using CandyLoader.Phone;
using MelonLoader;

[assembly: MelonInfo(typeof(CandyLoaderMod), "CandyLoader", "0.1.1-fixlab.18", "Yaman")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace CandyLoader;

public sealed class CandyLoaderMod : MelonMod
{
    private readonly SettingsPanel _panel = new();
    private bool _useNewInput;
    private bool _guiErrorLogged;
    private bool _keyErrorLogged;
    private bool _escErrorLogged;

    private bool F8Pressed()
    {
        if (!_useNewInput)
        {
            try
            {
                return UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F8);
            }
            catch (Exception e)
            {
                // Game uses only the new Input System (under IL2CPP this may surface as Il2CppException).
                _useNewInput = true;
                LoggerInstance.Msg("F8: eski Input kullanılamıyor (" + e.GetType().Name + "), yeni Input System kullanılacak.");
            }
        }
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.f8Key.wasPressedThisFrame;
    }

    /// <summary>Esc, read the same way as F8 (which also decides between the old and the new input).</summary>
    private bool EscPressed()
    {
        if (!_useNewInput)
        {
            try
            {
                return UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Escape);
            }
            catch (Exception)
            {
                _useNewInput = true;
            }
        }
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
    }

    /// <summary>The board or the old window, whichever is open. True when one was.</summary>
    private bool CloseWindow()
    {
        if (PlinkoBoard.IsOpen) { PlinkoBoard.Close(); return true; }
        if (_panel.IsOpen) { _panel.Close(); return true; }
        return false;
    }

    public override void OnGUI()
    {
        // The engine calls this several times a frame; with nothing open there is nothing to do.
        if (!_panel.IsOpen && !PlinkoBoard.IsOpen) return;
        try
        {
            _panel.Draw();
        }
        catch (Exception e)
        {
            if (_guiErrorLogged) return;
            _guiErrorLogged = true;
            LoggerInstance.Error("OnGUI hatası: " + e);
        }

        // Guards itself; never throws.
        PlinkoBoard.Draw();
        Attention.DrawOverBoard();
    }

    public override void OnInitializeMelon()
    {
        Exits.Window = CloseWindow;
        Exits.PhoneApp = PhoneApp.Back;
        BetSettings.Init();
        NetSettings.Init();
        SlotModule.Init();
        PlinkoModule.Init();
        // Finish the module's session reset before releasing local input and sound.
        NetRuntime.Vanilla -= PlinkoBoard.Close;
        NetRuntime.Vanilla += PlinkoBoard.Close;
        NetRuntime.Init();
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        try
        {
            PhoneApp.Forget();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Telefon sıfırlama hatası: " + e);
        }
        Exits.Register();

        try
        {
            _panel.ForceReset();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Panel kapatma hatası: " + e);
        }

        try
        {
            // A settled ball may still be animating.
            PlinkoBoard.ForceReset();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Plinko tahtası kapatma hatası: " + e);
        }

        try
        {
            // Covers joining as a guest and returning as host.
            if (SlotBets.GameDefaults != null)
                SlotBets.ApplyToAllMachines();
        }
        catch (Exception e)
        {
            LoggerInstance.Error("OnSceneWasLoaded hatası: " + e);
        }
    }

    public override void OnApplicationQuit()
    {
        try { NetRuntime.FlushPendingWorld(); }
        catch (Exception e) { NetRuntime.ErrorOnce("kapanışta kayıt", e); }
        try { StudioBoard.Close(releaseArt: true); }
        catch (Exception e) { NetRuntime.ErrorOnce("kapanışta Plinko", e); }
    }

    public override void OnUpdate()
    {
        try
        {
            if (F8Pressed())
            {
                // One window at a time: each gives the player's controls back before the other takes them.
                if (PlinkoBoard.IsOpen) PlinkoBoard.Close();
                // In a loaded game F8 is the phone. The main menu has no phone, so it keeps the window.
                if (_panel.IsOpen || !PhoneApp.Toggle()) _panel.Toggle();
            }
        }
        catch (Exception e)
        {
            if (!_keyErrorLogged)
            {
                _keyErrorLogged = true;
                LoggerInstance.Error("F8 hatası: " + e);
            }
        }

        // Process already queued results before either network or ball deadlines.
        NetRuntime.Tick();
        PlinkoModule.Tick();
        PhoneApp.Tick();
        Attention.Tick();
        _panel.KeepMouse();
        PlinkoBoard.KeepMouse();
        StudioBoard.Rest();
    }

    /// <summary>
    /// The game asks its screens about Esc during Update (Exits). Only when it did not ask this time, as in the main
    /// menu or while it ignores keys, is a window still open here and closed directly.
    /// </summary>
    public override void OnLateUpdate()
    {
        if (!_panel.IsOpen && !PlinkoBoard.IsOpen) return;
        try
        {
            if (EscPressed()) CloseWindow();
        }
        catch (Exception e)
        {
            if (_escErrorLogged) return;
            _escErrorLogged = true;
            LoggerInstance.Error("Esc hatası: " + e);
        }
    }
}
