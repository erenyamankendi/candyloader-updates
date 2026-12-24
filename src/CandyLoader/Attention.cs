#if CANDY_ART
using CandyLoader.Access.Domain;
using CandyLoader.Logic;
using CandyLoader.Net;
using CandyLoader.Phone;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.UI.Compass;
using UnityEngine;
using UnityEngine.UI;
#if CANDY_AUDIO
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Audio;
#endif
#endif

namespace CandyLoader;

/// <summary>
/// The banner at the top centre, right under the game's sleep and curfew lines: an announcement with police lights and a
/// siren, or a big win in gold. It has its own canvas, so it also shows over an open phone, and it never takes a click.
/// The Plinko board covers every canvas, so over an open board the banner is painted once more.
/// </summary>
internal static class Attention
{
#if CANDY_ART
    // Units of the game's compass canvas. Its two lines (sleep, curfew) end 110 below the top in 0.4.7 and 0.4.8.
    private const float Top = 116, Widest = 760, Narrowest = 360, Side = 26, TitleHeight = 40;
    private const float Seconds = 9f, FadeIn = .15f, FadeOut = .6f;
    private const float Blink = .5f; // one colour change: slow enough not to flicker

    private const float BoardTop = 10;

    private static readonly Color Back = new(.04f, .05f, .08f, .9f), Dim = new(.16f, .17f, .22f);

    private sealed record Look(string Title, Color Ink, Color Left, Color Right, string Sound);
    private static readonly Look Police = new("ATTENTION!", new(1f, .27f, .24f), new(1f, .16f, .16f), new(.2f, .45f, 1f), "siren");
    private static readonly Look Gold = new("JACKPOT!", new(1f, .8f, .3f), new(1f, .76f, .2f), new(1f, .76f, .2f), "jackpot");
    private static Look _look = Police;
    private static GUIStyle? _boardStyle;

    private static GameObject? _root;
    private static Canvas? _canvas;
    private static CanvasGroup? _group;
    private static RectTransform? _panel, _title, _body;
    private static Text? _titleText, _bodyText;
    private static Image? _left, _right;
    private static float _start = float.NegativeInfinity;
    private static bool _on;
#endif

    /// <summary>True while a banner is up.</summary>
    internal static bool Busy
    {
        get
        {
#if CANDY_ART
            return _on;
#else
            return false;
#endif
        }
    }

    /// <summary>An announcement. False when it cannot be shown; the caller then uses the game's notification box.</summary>
    internal static bool Show(string text)
    {
#if CANDY_ART
        return Raise(Police, text, silent: false);
#else
        return false;
#endif
    }

    /// <summary>A big win. Not shown is no loss: the winner has the money either way.</summary>
    internal static void Jackpot(string text, bool silent)
    {
#if CANDY_ART
        Raise(Gold, text, silent);
#endif
    }

#if CANDY_ART
    private static bool Raise(Look look, string text, bool silent)
    {
        try
        {
            text = RoomRules.Clean(text, RoomRules.MaxAnnouncement);
            if (text.Length == 0 || !Singleton<CompassManager>.InstanceExists) return false;
            if (_root == null) Build();
            _root!.SetActive(true);
            _canvas!.scaleFactor = GameScale();
            _look = look;
            _titleText!.text = look.Title;
            _titleText.color = look.Ink;
            Lay(text);
            _start = Time.unscaledTime;
            _on = true;
            Tick();
            if (silent) Sound.Stop();
            else Sound.Play(look.Sound);
            return true;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("duyuru", e);
            Close();
            return false;
        }
    }
#endif

    /// <summary>In OnGUI, after the board.</summary>
    internal static void DrawOverBoard()
    {
#if CANDY_ART
        if (!_on || _root == null || !PlinkoBoard.IsOpen || Event.current.type != EventType.Repaint) return;
        var old = GUI.color;
        try
        {
            float s = _canvas!.scaleFactor, a = _group!.alpha;
            Vector2 box = _panel!.sizeDelta, words = _body!.sizeDelta;
            float x = (Screen.width - box.x * s) / 2, y = BoardTop * s;
            StudioBoard.Fill(new Rect(x, y, box.x * s, box.y * s), Fade(new Color(Back.r, Back.g, Back.b, 1), a));
            StudioBoard.Fill(new Rect(x + 8 * s, y + 10 * s, 8 * s, (box.y - 20) * s), Fade(_left!.color, a));
            StudioBoard.Fill(new Rect(x + (box.x - 16) * s, y + 10 * s, 8 * s, (box.y - 20) * s), Fade(_right!.color, a));

            var style = _boardStyle ??= new GUIStyle(GUI.skin.label) { richText = false, alignment = TextAnchor.UpperCenter };
            float left = x + (box.x - words.x) / 2 * s;
            style.fontStyle = FontStyle.Bold;
            style.wordWrap = false;
            style.fontSize = (int)(30 * s);
            GUI.color = Fade(_look.Ink, a);
            GUI.Label(new Rect(left, y + 6 * s, words.x * s, (TitleHeight + 6) * s), _look.Title, style);
            style.wordWrap = true;
            style.fontSize = (int)(23 * s); // a touch smaller: this font runs wider than the banner's
            GUI.color = Fade(Color.white, a);
            GUI.Label(new Rect(left, y + (TitleHeight + 6) * s, words.x * s, (words.y + 14) * s), _bodyText!.text, style);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("tahtada duyuru", e);
        }
        finally { GUI.color = old; }
#endif
    }

    /// <summary>Every frame; does nothing while no announcement is up.</summary>
    internal static void Tick()
    {
#if CANDY_ART
        if (!_on) return;
        try
        {
            float t = Time.unscaledTime - _start;
            // The game's scene, and the banner with it, may be gone.
            if (_root == null || t >= Seconds) { Close(); return; }
            _canvas!.scaleFactor = GameScale();
            _group!.alpha = Mathf.Clamp01(Mathf.Min(t / FadeIn, (Seconds - t) / FadeOut));
            bool first = (int)(t / Blink) % 2 == 0;
            _left!.color = first ? _look.Left : Dim;
            _right!.color = first ? Dim : _look.Right;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("duyuru", e);
            Close();
        }
#endif
    }

#if CANDY_ART
    private static void Close()
    {
        _on = false;
        try { if (_root != null) _root.SetActive(false); }
        catch (Exception e) { NetRuntime.ErrorOnce("duyuru", e); }
    }

    private static Color Fade(Color c, float alpha) => new(c.r, c.g, c.b, c.a * alpha);

    /// <summary>The compass follows the screen and the game's own interface size; the banner follows the compass.</summary>
    private static float GameScale()
    {
        if (Singleton<CompassManager>.InstanceExists)
        {
            var canvas = Singleton<CompassManager>.Instance.Canvas;
            if (canvas != null && canvas.scaleFactor > .1f) return canvas.scaleFactor;
        }
        return Mathf.Max(.3f, Screen.height / 1080f);
    }

    private static void Build()
    {
        PhoneArt.Load();
        _root = new GameObject("CandyLoader Attention");
        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 30000;
        _group = _root.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;

        _panel = Picture(_root.transform, Back, 12).rectTransform;
        _panel.anchorMin = _panel.anchorMax = _panel.pivot = new Vector2(.5f, 1);
        _panel.anchoredPosition = new Vector2(0, -Top);
        _left = Light(0);
        _right = Light(1);
        _titleText = Label(PhoneArt.Heavy, 30, Color.white);
        _bodyText = Label(PhoneArt.Regular, 24, Color.white);
        _bodyText.fontStyle = FontStyle.Bold;
        _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _title = _titleText.rectTransform;
        _body = _bodyText.rectTransform;
    }

    private static void Lay(string text)
    {
        _bodyText!.text = text;
        // preferredWidth is for one line; preferredHeight then follows the width that was set.
        float width = Mathf.Clamp(_bodyText.preferredWidth + 4, Narrowest - 2 * Side, Widest - 2 * Side);
        _title!.sizeDelta = new Vector2(width, TitleHeight);
        _title.anchoredPosition = new Vector2(0, -8);
        _body!.sizeDelta = new Vector2(width, 30);
        float height = Mathf.Clamp(_bodyText.preferredHeight, 28, 90);
        _body.sizeDelta = new Vector2(width, height);
        _body.anchoredPosition = new Vector2(0, -8 - TitleHeight);
        _panel!.sizeDelta = new Vector2(width + 2 * Side, TitleHeight + height + 22);
    }

    private static Image Light(float side)
    {
        var image = Picture(_panel!, Dim, 4);
        var r = image.rectTransform;
        r.anchorMin = new Vector2(side, 0);
        r.anchorMax = new Vector2(side, 1);
        r.pivot = new Vector2(side, .5f);
        r.sizeDelta = new Vector2(8, -20);
        r.anchoredPosition = new Vector2(side == 0 ? 8 : -8, 0);
        return image;
    }

    private static Image Picture(Transform parent, Color color, float radius)
    {
        var go = new GameObject("Shape");
        go.transform.SetParent(parent, false);
        var image = go.AddComponent<Image>();
        image.sprite = PhoneArt.Round;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = PhoneArt.RoundBorder / radius;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text Label(Font font, int size, Color color)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(_panel, false);
        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.UpperCenter;
        text.supportRichText = false; // the words come from another player
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var r = text.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, 1);
        return text;
    }

    private static class Sound
    {
        private const float Gain = .55f;
#if CANDY_AUDIO
        private static readonly Dictionary<string, AudioClip> Clips = new(StringComparer.Ordinal);
        private static bool _broken;
        private static AudioSource? _source;
#endif

        internal static void Stop()
        {
#if CANDY_AUDIO
            try { if (_source != null) _source.Stop(); }
            catch (Exception e) { Fail(e); }
#endif
        }

        /// <summary>Never lets a sound problem take the banner down with it. One sound at a time.</summary>
        internal static void Play(string name)
        {
#if CANDY_AUDIO
            if (_broken) return;
            try
            {
                if (!Clips.TryGetValue(name, out var clip) || clip == null)
                    Clips[name] = clip = name == "siren" ? Make(name, SirenTone.Make(), 1, SirenTone.Rate)
                        : Make(name, Shipped(name), StudioPcm.Channels, StudioPcm.Rate);
                if (_source == null)
                {
                    _source = _root!.AddComponent<AudioSource>();
                    _source.playOnAwake = false;
                    _source.spatialBlend = 0f;
                    _source.loop = false;
                }
                _source.Stop();
                _source.clip = clip;
                _source.volume = Gain * PlayerVolume();
                _source.Play();
            }
            catch (Exception e) { Fail(e); }
#endif
        }

#if CANDY_AUDIO
        private static void Fail(Exception e)
        {
            _broken = true;
            NetRuntime.ErrorOnce("duyuru sesi", e);
        }

        /// <summary>The player's own master and effects volume.</summary>
        private static float PlayerVolume()
        {
            if (!PersistentSingleton<AudioManager>.InstanceExists) return 1;
            var a = PersistentSingleton<AudioManager>.Instance;
            return Mathf.Clamp01(a._masterVolume) * Mathf.Clamp01(a._fxVolume);
        }

        /// <summary>One of the board's own sounds.</summary>
        private static float[] Shipped(string name)
        {
            using var stream = typeof(Attention).Assembly.GetManifestResourceStream("CandyStudio.Sounds." + name + ".wav")
                ?? throw new InvalidDataException(name);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return StudioPcm.TryDecode(copy.ToArray(), out var samples) ? samples : throw new InvalidDataException(name);
        }

        // Looked up by name, as in StudioSound: this IL2CPP build lacks some of the audio calls.
        private static AudioClip Make(string name, float[] samples, int channels, int rate)
        {
            var create = typeof(AudioClip).GetMethod("Create", new[] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(bool) });
            var fill = typeof(AudioClip).GetMethod("SetData", new[] { typeof(Il2CppStructArray<float>), typeof(int) });
            if (create == null || fill == null) throw new NotSupportedException("AudioClip");
            var clip = create.Invoke(null, new object[] { "CandyLoader " + name, samples.Length / channels, channels, rate, false }) as AudioClip
                ?? throw new InvalidOperationException("AudioClip.Create");
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (fill.Invoke(clip, new object[] { new Il2CppStructArray<float>(samples), 0 }) is not true)
                throw new InvalidOperationException("AudioClip.SetData");
            return clip;
        }
#endif
    }
#endif
}
