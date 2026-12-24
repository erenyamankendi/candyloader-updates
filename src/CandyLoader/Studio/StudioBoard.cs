using CandyLoader.Logic;
using CandyLoader.Modules;
using CandyLoader.Net;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CandyLoader;

/// <summary>A fixed cabinet texture with only the live readings, effects and hit areas drawn per frame.
/// Money and multiplayer continue to be handled exclusively by PlinkoModule.</summary>
internal static partial class StudioBoard
{
#if CANDY_ART
    private static readonly StudioTimeline Timeline = new();
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    // Commit audio only after the entire view, including its mute control, rendered successfully.
    private static readonly List<(string Cue, float Pan)> Cues = new(3);
    private static readonly Action<string, float> QueueCue = (cue, pan) => Cues.Add((cue, pan));
    private const double RestSeconds = 60;
    private static double _restAt;
    private static bool _opening;
    private static int _volume = 2;
    private static bool _music = true;
    private static readonly bool Orbit = typeof(StudioBoard).Assembly
        .GetManifestResourceInfo("CandyStudio.Art.OrbitTable.png") != null;
    private static readonly float GateY = Orbit ? 206 : 225;
#endif

    internal static void Open()
    {
#if CANDY_ART
        if (_failed) return;
        Timeline.Reset(PlinkoModule.Landed ? PlinkoModule.Result : null);
        _opening = true;
#endif
    }

    internal static void Close(bool releaseArt = false)
    {
#if CANDY_ART
        _opening = false;
        Cues.Clear();
        Timeline.Reset();
        StudioSound.Stop();
        _restAt = Clock.Elapsed.TotalSeconds + RestSeconds;
        if (releaseArt) Release();
#endif
    }

    /// <summary>
    /// Every frame, for next to nothing: gives the board's pictures (tens of megabytes) back once it has been closed
    /// for a while. Opening it again loads them again.
    /// </summary>
    internal static void Rest()
    {
#if CANDY_ART
        if (Cache.Count == 0 || PlinkoBoard.IsOpen || Clock.Elapsed.TotalSeconds < _restAt) return;
        Release();
#endif
    }

    private static PlinkoOdds? _returnOdds;
    private static int _returnBet;
    private static string _returnText = "";

    /// <summary>The expected return as text; worked out again only for other odds or another stake.</summary>
    internal static string ReturnText(PlinkoOdds odds, int bet)
    {
        if (!ReferenceEquals(odds, _returnOdds) || bet != _returnBet)
        {
            _returnText = odds.ReturnPercent(bet).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            _returnOdds = odds;
            _returnBet = bet;
        }
        return _returnText;
    }

#if CANDY_ART
    /// <summary>One plain rectangle over the board. Only while painting.</summary>
    internal static void Fill(Rect area, Color color)
    {
        GUI.color = color;
        Picture.Draw(area, Art("White.png"));
    }
#endif

    internal static bool Panel(Rect area)
    {
#if CANDY_ART
        if (_panelFailed) return false;
        _restAt = Clock.Elapsed.TotalSeconds + RestSeconds; // the old window uses this art too
        var old = GUI.color;
        try
        {
            GUI.color = Color.white;
            Picture.Draw(area, Art("Panel.png"));
            return true;
        }
        catch (Exception) { _panelFailed = true; }
        finally { GUI.color = old; }
#endif
        return false;
    }

    internal static bool TryDraw(ref int bet, ref int count, bool enabled)
    {
#if CANDY_ART
        if (_failed) return false;
        // Pictures and texts are only worked out when they are painted. The buttons run in every pass, because the
        // engine numbers them in the layout pass. The first pass after opening runs whole: it loads the art before
        // any click can be taken.
        bool paint = _opening || Event.current.type == EventType.Repaint;
        var old = GUI.color;
        try
        {
            float w = Screen.width, h = Screen.height;
            if (w <= 0 || h <= 0)
            {
                StudioSound.Stop();
                return false;
            }
            var phase = PlinkoModule.Phase;
            var result = PlinkoModule.Result;
            bool landed = PlinkoModule.Landed;
            double progress = landed ? 1 : PlinkoModule.Progress;
            double clock = Clock.Elapsed.TotalSeconds;
            Cues.Clear();
            if (_opening) Cues.Add(("open", 0));
            if (phase == PlinkoRound.Phase.Falling || landed)
                Timeline.Advance(result, landed, progress, clock, QueueCue);
            _scale = Math.Min(w / 1600, h / 900);
            _x = (w - 1600 * _scale) / 2;
            _y = (h - 900 * _scale) / 2;
            var limits = PlinkoModule.Limits;
            bool idle = phase == PlinkoRound.Phase.Idle;
            if (idle) bet = PlinkoNet.ClampBet(bet, limits);
            var blocked = idle ? PlinkoBoard.BlockReason(count * bet, limits) : null;
            if (paint)
            {
            GUI.color = Orbit ? new Color(.022f,.03f,.09f) : new Color(.012f, .056f, .06f, 1);
            Picture.Draw(new Rect(0, 0, w, h), Art("White.png"));
            Image(Orbit ? "OrbitTable.png" : "Table.jpg", 0, 0, 1600, 900);
            Image(VolumeIcons[_volume], 1273, 107, 34, 34);
            if (Orbit) MusicLabel();
            if (Orbit && _opening) PrepareJackpot();
            Readouts(bet, count, limits, phase, landed, progress, blocked);
            if (result != null && (landed || phase == PlinkoRound.Phase.Falling))
            {
                Effects(result, landed, progress, clock);
                if (Orbit && _jackpotReady) JackpotEffects(result, landed, progress, clock);
            }
            else if (idle) Image(MultiMarbles[0], 951, GateY-27, 54, 54);
            }

            // Finish drawing before accepting any input. No second handler runs after a click.
            GUI.enabled = enabled && idle && bet > limits.Min;
            bool minus = Button(240,398,55,59);
            GUI.enabled = enabled && idle && bet < limits.Max;
            bool plus = Button(458,398,55,59);
            int choice = 0;
            GUI.enabled = enabled && idle;
            for (int i = 0; i < PlinkoNet.Counts.Count; i++)
                if (Button(282 + 48*i,306,44,40)) choice = PlinkoNet.Counts[i];
            GUI.enabled = enabled && idle && blocked == null;
            bool drop = Button(235,483,283,71);
            GUI.enabled = enabled && StudioSound.MusicAvailable;
            bool music = Orbit && Button(970,101,80,44);
            GUI.enabled = enabled;
            bool volume = Button(1262,96,55,55);
            bool close = Button(1324,96,55,55);
            if (close)
            {
                PlinkoBoard.Close();
                return true;
            }
            // Pool voices and upload all PCM once, after the art and controls succeed and before taking a drop.
            StudioSound.Prepare();
            _opening = false;
            if (volume)
            {
                _volume = (_volume + 2) % 3;
                StudioSound.SetVolume(_volume == 2 ? .7f : _volume == 1 ? .32f : 0);
            }
            if (music) _music = !_music;
            if (Orbit)
            {
                double left = phase == PlinkoRound.Phase.Falling && result != null
                    ? (1-progress)*PlinkoRound.Duration(result.Count) : double.PositiveInfinity;
                StudioSound.MusicFrame(_music, left, Timeline.HitTime, clock);
            }
            // Only the final, unshifted win cue can start the fanfare. Early impact audio carries no result.
            foreach (var (cue, pan) in Cues)
                StudioSound.Play(cue == "lift" && Orbit && landed && result != null && HasTwenty(result)
                    ? "jackpot" : cue, pan);
            if (volume || music) StudioSound.Play("click");
            else if (minus || plus)
            {
                bet = PlinkoNet.ClampBet(BetLadder.Step(bet, minus ? -1 : 1, PlinkoNet.MaxRound), limits);
                StudioSound.Play("click");
            }
            else if (choice != 0)
            {
                count = choice;
                StudioSound.Play("click");
            }
            else if (drop) PlinkoModule.Drop(bet, count);
            return true;
        }
        catch (Exception e)
        {
            _failed = true;
            Close(releaseArt: true);
            NetRuntime.ErrorOnce("Plinko visual fallback to classic board", e);
        }
        finally { GUI.color = old; GUI.enabled = enabled; }
#endif
        return false;
    }

#if CANDY_ART
    private static bool _failed, _panelFailed;
    private static float _scale, _x, _y;
    private static readonly Dictionary<string, Texture2D> Cache = new(StringComparer.Ordinal);
    private static readonly string Prefix = Orbit ? "Orbit" : "";
    private static readonly string[] VolumeIcons = Enumerable.Range(0,3).Select(i => Prefix+"Volume"+i+".png").ToArray();
    private static readonly string[] MultiMarbles = Enumerable.Range(1,10)
        .Select(i => Prefix+"Marble"+(i==1 ? "" : i.ToString())+".png").ToArray();
    private static readonly string[] KeyIcons = Enumerable.Range(0,7).Select(i => Prefix+"Key"+i+".png").ToArray();
    private static readonly Color Ivory = Orbit ? new(.97f,.96f,1) : new(1,.965f,.85f),
        Gold = Orbit ? new(1,.86f,.58f) : new(1,.82f,.51f),
        Mint = Orbit ? new(.61f,.9f,1) : new(.47f,.99f,.85f),
        Coral = Orbit ? new(1,.62f,.57f) : new(1,.65f,.54f),
        Dark = Orbit ? new(.067f,.078f,.196f) : new(.015f,.115f,.119f);
    private static GUIStyle? _style;

    private static Texture2D Art(string name)
    {
        if (Cache.TryGetValue(name, out var ready) && ready != null) return ready;
        using var src = typeof(StudioBoard).Assembly.GetManifestResourceStream("CandyStudio.Art." + name)
            ?? throw new InvalidDataException("Missing artwork: " + name);
        if (src.Length <= 0 || src.Length > 8_388_608) throw new InvalidDataException(name);
        var data = new byte[(int)src.Length];
        for (int offset = 0; offset < data.Length;)
        {
            int n = src.Read(data, offset, data.Length - offset);
            if (n <= 0) throw new EndOfStreamException();
            offset += n;
        }
        var texture = new Texture2D(2, 2);
        try
        {
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(data), true))
                throw new InvalidDataException(name);
            texture.wrapMode = TextureWrapMode.Clamp;
            return Cache[name] = texture;
        }
        catch { UnityEngine.Object.Destroy(texture); throw; }
    }

    private static void Release()
    {
        foreach (var texture in Cache.Values)
            try { if (texture != null) UnityEngine.Object.Destroy(texture); } catch (Exception) { }
        Cache.Clear();
        Picture.Clear();
        _style = null;
    }

    private static Rect Area(float x, float y, float w, float h) =>
        new(_x + _scale*x, _y + _scale*y, w*_scale, h*_scale);

    private static void Image(string name, float x, float y, float width, float height, float alpha = 1)
    {
        GUI.color = new Color(1, 1, 1, alpha);
        Picture.Draw(Area(x, y, width, height), Art(name));
    }

    private static bool Button(float x, float y, float w, float h) =>
        GUI.Button(Area(x, y, w, h), "", GUIStyle.none);

    private static void Label(string text, float x, float y, float w, float size, Color ink,
        TextAnchor align = TextAnchor.MiddleRight, bool wrap = false)
    {
        _style ??= new GUIStyle(GUI.skin.label) { richText = false, clipping = TextClipping.Clip };
        _style.fontSize = Math.Max(9,(int)Math.Round(size*_scale));
        _style.fontStyle = size >= 18 ? FontStyle.Bold : FontStyle.Normal;
        _style.alignment = align;
        _style.wordWrap = wrap;
        GUI.color = ink;
        GUI.Label(Area(x, y-(wrap?36:20), w, wrap?72:40),text,_style);
    }

    // The same few amounts are written every frame.
    private static readonly Dictionary<int, string> MoneyTexts = new();

    private static string Money(int amount)
    {
        if (MoneyTexts.TryGetValue(amount, out var text)) return text;
        if (MoneyTexts.Count >= 64) MoneyTexts.Clear();
        return MoneyTexts[amount] = (amount < 0 ? "−$" : "$") +
            PlinkoEnglish.Amount(Math.Abs((long)amount) > int.MaxValue ? int.MaxValue : Math.Abs(amount));
    }

    private static void Strip(float x, float y, float width, float height, Color color)
    {
        GUI.color = color;
        Picture.Draw(Area(x, y, width, height), Art("White.png"));
    }

    private static void MusicLabel()
    {
        bool active = _music && StudioSound.MusicAvailable;
        var ink = active ? Mint : new Color(.64f,.68f,.8f);
        Label("Music",973,123,54,16,ink,TextAnchor.MiddleCenter);
        if (!active) Strip(1029,122,13,2,ink);
        else
        {
            Strip(1029,119,3,9,ink);
            Strip(1034,115,3,17,ink);
            Strip(1039,117,3,13,ink);
        }
    }

    private static void Readouts(int bet, int count, PlinkoNet.Limits limits, PlinkoRound.Phase phase, bool landed, double progress,
        string? blocked)
    {
        // The net amount is already settled. Do not reveal the result while the ball is falling.
        string balance = phase == PlinkoRound.Phase.Falling ? "…"
            : PlinkoModule.Cash is float v && float.IsFinite(v)
                ? Money((int)Math.Clamp(Math.Floor((double)v), -int.MaxValue, int.MaxValue)) : "—";
        Label(balance, 1111, 124, 124, 17, Ivory);
        // Cover only the original separator and the baked single-amount caption.
        if (!Orbit) Strip(228,305,298,80,new Color(.05f,.153f,.17f));
        Label("Balls",233,326,44,16,Gold,TextAnchor.MiddleLeft);
        for (int i=0; i<PlinkoNet.Counts.Count; i++)
        {
            int option=PlinkoNet.Counts[i];
            bool selected=option==count;
            float x=282+48*i;
            if (!Orbit) Strip(x,307,44,38,selected ? Mint : new Color(.105f,.225f,.235f));
            else if (selected) Image("OrbitSelected.png",x,306,44,40);
            Label(option.ToString(),x,326,44,18,selected ? Dark : Ivory,TextAnchor.MiddleCenter);
        }
        Label("Per ball",233,369,94,16,Ivory,TextAnchor.MiddleLeft);
        Label("Round limit " + Money(limits.Max),319,369,203,15,Gold);
        Label("Total",233,573,92,16,Ivory,TextAnchor.MiddleLeft);
        Label(Money(bet * count),324,573,198,18,blocked == null ? Mint : Coral);
        Label(Money(bet), 294, 426, 164, 25, Ivory, TextAnchor.MiddleCenter);
        var odds = PlinkoModule.DisplayOdds;
        if (!odds.IsDefault)
            Label("Custom odds  ·  F8  ›  Plinko",500,124,458,18,Gold,TextAnchor.MiddleCenter);
        Label(ReturnText(odds, bet) + "%",
            430,769,91,17,Mint);

        var last = Timeline.Last;
        if (last != null) Label(last.Count == 1 ? PlinkoEnglish.Multiplier(last.Slot)
            : last.Count + " balls · " + Money(last.TotalBet),318,621,203,17,Gold);
        int net = last == null ? 0 : last.TotalWin - last.TotalBet;
        Label(last == null ? "—" : Money(last.TotalWin), 335,661,186,19,Ivory);
        Label(last == null ? "—" : (net > 0 ? "+" : "") + Money(net), 335,698,186,19,net > 0 ? Mint : net < 0 ? Coral : Ivory);
        var status = PlinkoModule.Status;
        string falling = count == 1 ? "Ball falling" : count + " balls falling";
        if (phase != PlinkoRound.Phase.Idle || blocked != null || count > 1)
        {
            Image(Orbit ? "OrbitBusy.png" : "Busy.png",232,480,288,76);
            string action = phase == PlinkoRound.Phase.Waiting ? "Waiting for host…"
                : phase == PlinkoRound.Phase.Falling ? falling : blocked ?? ("Drop " + count + " balls");
            Label(action,238,515,278,20,blocked == null ? Mint : Coral,TextAnchor.MiddleCenter);
            if (phase == PlinkoRound.Phase.Falling && progress > 0)
            {
                GUI.color = Mint;
                Picture.Draw(Area(248,540,(float)(257*progress),3), Art("White.png"));
            }
        }
        if (phase == PlinkoRound.Phase.Idle && status.IsError)
            Label(PlinkoEnglish.Message(NetRuntime.Clean(status.Text)),580,210,360,15,Coral,TextAnchor.MiddleLeft,true);
        else Label(phase == PlinkoRound.Phase.Falling ? falling : phase == PlinkoRound.Phase.Waiting
            ? "Waiting for host…" : landed ? "Round complete" : "Ready",582,201,326,16,Mint,TextAnchor.MiddleLeft);
    }

    // The glow sprite already contains a warm falloff. Tint the white core, keeping the halo soft.
    private static readonly Color SeaGlass = new(.28f, 1, 1), Amber = new(1, .79f, .35f);

    private static void Glow(Texture2D texture, float x, float y, float radius, Color tint, float alpha)
    {
        GUI.color = new Color(tint.r, tint.g, tint.b, alpha);
        Picture.Draw(Area(x-radius,y-radius,2*radius,2*radius),texture);
    }

    // Each side follows the same clock as the peg contacts, independent of the path or payout.
    private static void RailLights(Texture2D glow, float at, float fade = 1)
    {
        for (int i=0; i<PlinkoNet.Rows; i++)
        {
            float age=at-(i+1), pulse=age<0 ? 0 : Math.Max(0,1-age);
            float r=age<0 ? 10 : 16+8*pulse;
            float alpha=fade*(age<0 ? .21f : .68f+.32f*pulse);
            var tint=i>=PlinkoNet.Rows-3 ? Amber : SeaGlass;
            float dx=78+i*29, y=263+i*38;
            GUI.color=new Color(tint.r,tint.g,tint.b,alpha);
            Picture.Draw(Area(978-dx-r,y-r,2*r,2*r),glow);
            Picture.Draw(Area(978+dx-r,y-r,2*r,2*r),glow);
        }
    }

    // Three banks of lights trace the baked seating arcs once after the last ball.
    // The audience reacts to the arrival, never to the payout or the chosen slot.
    private static void AudienceWave(double seconds)
    {
        if (!Orbit || seconds <= 0 || seconds >= 1.2) return;
        var light = Art("Impact.png");
        var ice = new Color(.58f,.80f,1);
        for (int row=0; row<3; row++)
        {
            float u = (float)((seconds-.22*row)/.76);
            if (u<=0 || u>=1) continue;
            float pulse = MathF.Sin(MathF.PI*u);
            float radius = 8+6*pulse;
            float start = 314+23*row, tier = row==0 ? 10 : row==1 ? 38 : 88;
            for (int side=-1; side<=1; side+=2)
            {
                // Stop the left-hand wave short of the controls.
                float dx = start + ((side<0 ? 398 : 519)-start)*u;
                float y = 576-.00055f*dx*dx+tier;
                Glow(light,978+side*dx,y,radius,ice,.84f*pulse);
            }
        }
    }

    private static void Effects(PlinkoNet.Result result, bool landed, double t, double now)
    {
        if (result.Count > 1)
        {
            MultiEffects(result, landed, t);
            if (!landed) return;
        }
        var (x, y) = StudioTimeline.Marble(result.PathAt(result.Count - 1),t);
        if (landed)
        {
            if (result.Count == 1) Image(KeyIcons[Math.Min(result.Slot, 12-result.Slot)], x-29,726,58,56);
            AudienceWave(now - Timeline.HitTime);
            float age = (float)((now - Timeline.HitTime)/.83);
            if (age >= 0 && age < .5f)
            {
                float u=age*2, r=17+52*MathF.Sqrt(u);
                RailLights(Art("Impact.png"),PlinkoNet.Rows+1,1-u);
                // Keep the impact above the multiplier text even in the outermost slots.
                Image("Ring.png",x-r,y-r*.31f,r*2,r*.62f,.92f*(1-u));
            }
            if (result.TotalWin > result.TotalBet && age >= 0 && age < 1 &&
                !(Orbit && _jackpotReady && HasTwenty(result)))
            {
                for (int i=0; i<24; i++)
                {
                    float v=i*17%23/23f;
                    float r=1.2f+v*3;
                    Image("Star.png",x+MathF.Sin(24*i)*age*100-r,y-age*(80+v*144)+age*age*180-r,
                        r*2,r*2,MathF.Sin(MathF.PI*age));
                }
            }
        }
        else
        {
            float at=(float)(t*(PlinkoNet.Rows+1));
            var glow=Art("Impact.png");
            RailLights(glow,at);
            if (at < 1)
                Glow(Art("Ring.png"),978,GateY,27+23*at,SeaGlass,.85f*(1-at));
            for(int pin=Math.Max(1,(int)at-1);pin<=Math.Min((int)at,PlinkoNet.Rows);pin++)
            {
                float d=(at-pin)/1.4f;
                if(d>=1)continue;
                float px=978+58*(float)StudioTimeline.PinX(result.Path,pin),py=263+(pin-1)*38;
                float r=9+21*MathF.Sqrt(d);
                bool finalRows=pin>PlinkoNet.Rows-3;
                Glow(glow,px,py,finalRows ? 49 : 40,finalRows ? Amber : SeaGlass,1-d);
                Image("Ring.png",px-r,py-r,r*2,r*2,1-d);
                // A short spray away from the departing ball, not a second hit or a reward.
                if (finalRows && d<.65f)
                {
                    float u=d/.65f, away=result.Path[pin-1]=='R' ? -1 : 1;
                    for (int k=0;k<3;k++)
                    {
                        float sx=px+away*(7+(18+9*k)*u);
                        float sy=py-(29-13*k)*u+16*u*u;
                        Glow(glow,sx,sy,11-5*u,Amber,1-u);
                    }
                }
            }
            var trail=at>=PlinkoNet.Rows-2 ? Amber : SeaGlass;
            for(int i=6;i>=1;i--)
            {
                double sample=t-i*.008;
                if (sample<0) continue;
                var (tx,ty)=StudioTimeline.Marble(result.Path,sample);
                Glow(glow,tx,ty,29-3*i,trail,.78f-.11f*i);
            }
        }
        if (result.Count == 1) Image(MultiMarbles[0],x-27,y-27,54,54);
    }

    private static void MultiEffects(PlinkoNet.Result result, bool landed, double progress)
    {
        Span<int> arrivals = stackalloc int[PlinkoNet.Rows+1];
        Span<int> firstAt = stackalloc int[PlinkoNet.Rows+1];
        arrivals.Clear();
        var glow = Art("Impact.png");
        if (!landed)
        {
            double first = PlinkoRound.BallProgress(progress,0,result.Count);
            RailLights(glow,(float)(first*(PlinkoNet.Rows+1)));
            if (first < 1.0/(PlinkoNet.Rows+1))
                Glow(Art("Ring.png"),978,GateY,27+23*(float)(first*13),SeaGlass,.85f*(1-(float)(first*13)));
        }
        for (int i=0; i<result.Count; i++)
        {
            double t = landed ? 1 : PlinkoRound.BallProgress(progress,i,result.Count);
            if (t < 0) continue;
            if (t >= 1)
            {
                int slot = result.SlotAt(i);
                if (arrivals[slot]++ == 0) firstAt[slot] = i;
                continue;
            }
            string path = result.PathAt(i);
            var (x,y) = StudioTimeline.Marble(path,t);
            float at = (float)(t*(PlinkoNet.Rows+1));
            int pin = (int)at;
            Color hue = pin >= 10 ? Amber : SeaGlass;
            if (pin >= 1 && pin <= PlinkoNet.Rows && at-pin < .65f)
            {
                float px = 978+58*(float)StudioTimeline.PinX(path,pin);
                Glow(glow,px,263+(pin-1)*38,28,hue,1-(at-pin)/.65f);
            }
            if (t > .018)
            {
                var (tx,ty) = StudioTimeline.Marble(path,t-.018);
                Glow(glow,tx,ty,21,hue,.68f);
            }
            Image(MultiMarbles[i],x-22,y-22,44,44);
        }
        for (int slot=0; slot<arrivals.Length; slot++)
        {
            if (arrivals[slot] == 0) continue;
            float x = 978+(slot-6)*58;
            Image(KeyIcons[Math.Min(slot,12-slot)],x-29,726,58,56);
            if (arrivals[slot] == 1) Image(MultiMarbles[firstAt[slot]],x-22,682,44,44);
            else
            {
                Strip(x-16,692,32,24,Orbit ? Dark : new Color(.04f,.18f,.19f));
                Label(arrivals[slot].ToString(),x-17,704,34,18,Gold,TextAnchor.MiddleCenter);
            }
        }
    }
#endif
}
