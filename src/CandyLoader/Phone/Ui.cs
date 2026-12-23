#if CANDY_ART
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CandyLoader.Phone;

/// <summary>
/// Draws a page the way the design does (a list of shapes on a 320 x 586 sheet) but keeps the objects. A second
/// drawing of the same page touches only what changed, so an unchanged page costs no canvas rebuild.
/// </summary>
internal sealed class Ui
{
    internal const float Scale = 655f / 320f;
    private enum Kind { Picture, Text, Hit }

    private sealed class Node
    {
        public GameObject Go = null!;
        public RectTransform Rect = null!;
        public Image? Image;
        public Text? Text;
        public Action? Click;
        public bool On = true;
        public int Order = -1;
        public Vector4 Place = new(float.NaN, 0, 0, 0);
        public Sprite? Sprite;
        public float Radius = -1;
        public Color32 Ink;
        public bool Inked, Blocks;
        public string? Value;
        public (float Size, int Weight, TextAnchor Align, bool Wrap) Style;
    }

    private readonly Transform _parent;
    private readonly int _layer;
    private readonly List<Node>[] _pools = { new(), new(), new() };
    private readonly int[] _used = new int[3];
    private readonly Action _clicked;
    private int _order;
    private bool _moved;

    /// <param name="clicked">Runs after any button's own action.</param>
    public Ui(Transform parent, int layer, Action clicked)
    {
        _parent = parent;
        _layer = layer;
        _clicked = clicked;
    }

    public void Begin()
    {
        Array.Clear(_used, 0, _used.Length);
        _order = 0;
        _moved = false;
    }

    public void End()
    {
        for (int k = 0; k < _pools.Length; k++)
            for (int i = _used[k]; i < _pools[k].Count; i++)
            {
                var n = _pools[k][i];
                if (!n.On) continue;
                n.On = false;
                n.Click = null;
                n.Go.SetActive(false);
            }
    }

    // ---- shapes ----

    public void Box(float x, float y, float w, float h, Color32 ink, float radius = 0, bool blocks = false)
    {
        var n = Take(Kind.Picture);
        SetPlace(n, x, y, w, h);
        SetPicture(n, radius > 0 ? PhoneArt.Round : PhoneArt.Solid, radius);
        SetInk(n, ink);
        if (n.Blocks != blocks) n.Image!.raycastTarget = n.Blocks = blocks;
    }

    public void Dot(float x, float y, float r, Color32 ink) => Box(x - r, y - r, 2 * r, 2 * r, ink, r);

    public void Picture(Sprite sprite, float x, float y, float w, float h, Color32 ink)
    {
        var n = Take(Kind.Picture);
        SetPlace(n, x, y, w, h);
        SetPicture(n, sprite, 0);
        SetInk(n, ink);
        if (n.Blocks) n.Image!.raycastTarget = n.Blocks = false;
    }

    /// <summary>One line, vertically centred on y. Text wider than max is set smaller, as the design's canvas does.</summary>
    public void Text(string value, float x, float y, float size, Color32 ink, int weight = 600,
        TextAnchor align = TextAnchor.MiddleLeft, float max = 300)
    {
        float left = align == TextAnchor.MiddleLeft ? x : align == TextAnchor.MiddleRight ? x - max : x - max / 2;
        Write(value, left, y - size, max, size * 2, size, ink, weight, align, false);
    }

    /// <summary>A centred paragraph that wraps inside w.</summary>
    public void Paragraph(string value, float x, float y, float w, float h, float size, Color32 ink) =>
        Write(value, x, y, w, h, size, ink, 600, TextAnchor.UpperCenter, true);

    /// <summary>The same from the left edge.</summary>
    public void Lines(string value, float x, float y, float w, float h, float size, Color32 ink) =>
        Write(value, x, y, w, h, size, ink, 600, TextAnchor.UpperLeft, true);

    /// <summary>An invisible button over whatever was drawn there; it lightens on hover and darkens on press.</summary>
    public void Hit(float x, float y, float w, float h, Action click, float radius = 9)
    {
        var n = Take(Kind.Hit);
        SetPlace(n, x, y, w, h);
        SetPicture(n, PhoneArt.Round, radius);
        n.Click = click;
    }

    // ---- nodes ----

    private void Write(string value, float x, float y, float w, float h, float size, Color32 ink, int weight, TextAnchor align, bool wrap)
    {
        var n = Take(Kind.Text);
        SetPlace(n, x, y, w, h);
        SetInk(n, ink);
        var style = (size, weight, align, wrap);
        if (n.Value == value && n.Style == style) return;
        var t = n.Text!;
        if (n.Style != style)
        {
            t.font = weight >= 800 ? PhoneArt.Heavy : PhoneArt.Regular;
            t.fontStyle = weight is >= 600 and < 800 ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = align;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        }
        int full = (int)MathF.Round(size * Scale);
        t.fontSize = full;
        t.text = value;
        if (!wrap && value.Length > 0)
        {
            float wide = t.preferredWidth, room = w * Scale;
            if (wide > room) t.fontSize = Math.Max(8, (int)(full * room / wide));
        }
        n.Value = value;
        n.Style = style;
    }

    private static void SetPlace(Node n, float x, float y, float w, float h)
    {
        var place = new Vector4(x, y, w, h);
        if (n.Place == place) return; // NaN at first: never equal
        n.Place = place;
        n.Rect.anchoredPosition = new Vector2(x * Scale, -y * Scale);
        n.Rect.sizeDelta = new Vector2(w * Scale, h * Scale);
    }

    private static void SetPicture(Node n, Sprite sprite, float radius)
    {
        if (ReferenceEquals(n.Sprite, sprite) && n.Radius == radius) return;
        n.Sprite = sprite;
        n.Radius = radius;
        var image = n.Image!;
        image.sprite = sprite;
        image.type = radius > 0 ? Image.Type.Sliced : Image.Type.Simple;
        if (radius > 0) image.pixelsPerUnitMultiplier = PhoneArt.RoundBorder / (radius * Scale);
    }

    private static void SetInk(Node n, Color32 ink)
    {
        if (n.Inked && n.Ink.r == ink.r && n.Ink.g == ink.g && n.Ink.b == ink.b && n.Ink.a == ink.a) return;
        n.Inked = true;
        n.Ink = ink;
        var color = new Color(ink.r / 255f, ink.g / 255f, ink.b / 255f, ink.a / 255f);
        if (n.Image != null) n.Image.color = color; else n.Text!.color = color;
    }

    private Node Take(Kind kind)
    {
        var pool = _pools[(int)kind];
        int at = _used[(int)kind]++;
        Node n;
        if (at < pool.Count) n = pool[at];
        else pool.Add(n = Make(kind));
        if (!n.On)
        {
            n.On = true;
            n.Go.SetActive(true);
        }
        // Later shapes cover earlier ones. After one move the remembered places of the rest are no longer certain.
        int order = _order++;
        if (_moved || n.Order != order)
        {
            _moved = true;
            n.Order = order;
            n.Rect.SetSiblingIndex(order);
        }
        return n;
    }

    private Node Make(Kind kind)
    {
        var go = new GameObject(kind.ToString()) { layer = _layer };
        go.transform.SetParent(_parent, false);
        var n = new Node { Go = go };
        if (kind == Kind.Text)
        {
            var t = go.AddComponent<Text>();
            t.raycastTarget = false;
            t.supportRichText = false; // names come from other players
            t.verticalOverflow = VerticalWrapMode.Overflow;
            n.Text = t;
        }
        else
        {
            var image = go.AddComponent<Image>();
            image.raycastTarget = kind == Kind.Hit;
            n.Image = image;
        }
        n.Rect = go.GetComponent<RectTransform>();
        n.Rect.anchorMin = n.Rect.anchorMax = n.Rect.pivot = new Vector2(0, 1);
        n.Rect.localScale = Vector3.one;
        if (kind != Kind.Hit) return n;

        var button = go.AddComponent<Button>();
        button.targetGraphic = n.Image;
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1, 1, 1, 0);
        colors.highlightedColor = new Color(1, 1, 1, .14f);
        colors.pressedColor = new Color(.03f, .11f, .17f, .22f);
        colors.disabledColor = new Color(1, 1, 1, 0);
        colors.fadeDuration = .06f;
        button.colors = colors;
        button.onClick.AddListener((UnityAction)(Action)(() => Clicked(n)));
        return n;
    }

    private void Clicked(Node n)
    {
        try
        {
            var click = n.Click;
            if (click == null) return;
            // A selected button would answer the space and enter keys later on.
            var events = EventSystem.current;
            if (events != null) events.SetSelectedGameObject(null);
            click();
            _clicked();
        }
        catch (Exception e)
        {
            Net.NetRuntime.ErrorOnce("telefon düğmesi", e);
        }
    }
}
#endif
