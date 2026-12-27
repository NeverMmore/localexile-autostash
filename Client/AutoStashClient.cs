using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;
using LocalExile.Client.Sdk.Protocol;

namespace AutoStash;

/// <summary>One pickup from the server half, with the look chosen in the mod's settings.</summary>
public sealed record PickupShown(string Id, string Icon, string Name, int Count, bool Full, string Side, int Height, int IconSize, int Seconds);

/// <summary>Tells the server half that this client can draw.</summary>
public sealed record Hello(int Version);

/// <summary>Draws what was picked up at the side of the screen: an icon and a count per item type. Messages and drawing both
/// run on the game thread.</summary>
public sealed class AutoStashClient : IClientMod
{
    const string FontPath = "Art/2DArt/Fonts/FrizQuadrataITC.ttf";
    readonly PickupRows rows = new();
    IClientContext? context;
    OverlayFontHandle font;

    public void Load(IClientContext host)
    {
        context = host;
        font = host.Game.Overlay.LoadFontFromFile(FontPath, 48f);
        host.TrackDisposable(host.Net.OnGameThread<PickupShown>(Shown));
        host.TrackDisposable(host.Game.Overlay.RegisterRenderer("autostash", Draw, 10, drawWhenHidden: true));
        host.Net.HandshakeCompleted += Connected;
        host.Game.Lifecycle.AreaEntered += Entered;
        SayHello();
        host.Logger.Info("autostash: pickup list ready.");
    }

    public void Unload()
    {
        if (context is not { } host) return;
        context = null;
        host.Net.HandshakeCompleted -= Connected;
        host.Game.Lifecycle.AreaEntered -= Entered;
        if (font.IsValid) host.Game.Overlay.DestroyFont(font);
        font = default;
        rows.Clear();
    }

    void Connected(ServerHandshake _) => SayHello();

    void Entered(AreaEventArgs _) => SayHello();

    void SayHello()
    {
        if (context is { } host && host.Net.Transport.IsConnected) host.Net.Send(new Hello(1));
    }

    void Shown(PickupShown message)
    {
        if (context is not { } host || message.Count <= 0) return;
        var overlay = host.Game.Overlay;
        var texture = message.Icon.Length > 0 ? overlay.LoadGameTexture(message.Icon) : default;
        // An icon of another mod's item that the server does not know: the client's own tables may.
        if (!texture.IsValid && host.Game.Ui.TryResolveItemArt(message.Id, out var art) && art is { IconPath.Length: > 0 })
            texture = overlay.LoadGameTexture(art.IconPath);
        float aspect = texture.IsValid && overlay.TryGetTextureSize(texture, out uint w, out uint h) && h > 0 ? (float)w / h : 1f;
        rows.Add(message, texture, aspect, Environment.TickCount64);
    }

    void Draw(IOverlayDraw ui)
    {
        if (context is not { } host || !rows.Any(Environment.TickCount64)) return;
        var screens = host.Game.Screens;
        if (!screens.IsInGame || Open(GamePanel.PassiveTree) || Open(GamePanel.AtlasPassiveTree) || Open(GamePanel.EscapeMenu)) return;
        bool covered = rows.OnRight
            ? Open(GamePanel.Inventory)
            : Open(GamePanel.Stash) || Open(GamePanel.CharacterSheet) || Open(GamePanel.VendorBuy) || Open(GamePanel.VendorSell);
        rows.Draw(ui, font, covered, Environment.TickCount64);
        bool Open(GamePanel panel) => screens.IsPanelOpen(panel);
    }
}

/// <summary>The rows on screen, oldest at the top. Picking up more of the same adds to its row.</summary>
public sealed class PickupRows
{
    public const int Most = 10;
    const long FadeMs = 600;
    const float FontPx = 18f, FallbackFontPx = 13f;

    sealed class Row
    {
        public required string Key, Name;
        public required OverlayTextureHandle Icon;
        public required float Aspect;
        public long Count, Until;
        public bool Full;
    }

    readonly List<Row> rows = [];
    int height = 40, iconSize = 40;

    public bool OnRight { get; private set; } = true;
    public IEnumerable<(string Name, long Count)> Shown => rows.Select(r => (r.Name, r.Count));

    public void Clear() => rows.Clear();

    public bool Any(long now)
    {
        rows.RemoveAll(r => r.Until <= now);
        return rows.Count > 0;
    }

    public void Add(PickupShown m, OverlayTextureHandle icon, float aspect, long now)
    {
        Any(now);
        OnRight = m.Side != "left";
        height = Math.Clamp(m.Height, 5, 90);
        iconSize = Math.Clamp(m.IconSize, 20, 96);
        string key = m.Id + "|" + m.Icon;
        var row = rows.Find(r => r.Key == key);
        if (row is null)
        {
            if (rows.Count >= Most) rows.RemoveAt(0);
            rows.Add(row = new Row { Key = key, Name = m.Name, Icon = icon, Aspect = aspect });
        }
        row.Count += m.Count;
        row.Full = m.Full;
        row.Until = now + Math.Clamp(m.Seconds, 2, 60) * 1000L;
    }

    public void Draw(IOverlayDraw ui, OverlayFontHandle font, bool covered, long now)
    {
        float screenW = ui.State.DisplayWidth, screenH = ui.State.DisplayHeight;
        if (screenW <= 0 || screenH <= 0) return;
        float unit = screenH / 1080f, size = iconSize * unit, step = size + 4 * unit, margin = 14 * unit;
        // A side panel (inventory, stash) is about 0.62 of the screen's height wide: stand beside it.
        float edge = margin + (covered ? 0.62f * screenH : 0);
        float top = Math.Max(0, Math.Min(height / 100f * screenH, screenH - margin - rows.Count * step));
        // The overlay multiplies text by its own scale; the list has its own size.
        float text = size * 0.5f / (font.IsValid ? FontPx : FallbackFontPx) / (ui.Scale > 1f ? ui.Scale : 1f);

        ui.BeginScreenDraw(OverlayDrawLayer.Background);
        try
        {
            if (font.IsValid) ui.PushFont(font, FontPx);
            try
            {
                foreach (var row in rows)
                {
                    byte alpha = (byte)(255 * Math.Clamp((row.Until - now) / (float)FadeMs, 0f, 1f));
                    string label = row.Icon.IsValid ? $"×{row.Count}" : $"{row.Name} ×{row.Count}";
                    var measured = ui.CalcTextSize(label);
                    float textW = measured.X * text, textH = measured.Y * text, gap = 6 * unit;
                    float iconBox = row.Icon.IsValid ? size : 0;
                    float width = iconBox + gap + textW;
                    float x = OnRight ? screenW - edge - width : edge;
                    float iconX = OnRight ? x + textW + gap : x, textX = OnRight ? x : x + iconBox + gap;
                    ui.DrawRect(x - gap, top, x + width + gap, top + size, OverlayColors.Rgba(0, 0, 0, (byte)(alpha * 0.45f)), filled: true, rounding: 4 * unit);
                    if (row.Icon.IsValid)
                    {
                        float w = row.Aspect >= 1 ? size : size * row.Aspect, h = row.Aspect >= 1 ? size / row.Aspect : size;
                        float ix = iconX + (size - w) / 2, iy = top + (size - h) / 2;
                        ui.DrawImage(row.Icon, ix, iy, ix + w, iy + h, OverlayColors.Rgba(255, 255, 255, alpha));
                    }
                    float ty = top + (size - textH) / 2;
                    ui.DrawText(textX + 1.5f * unit, ty + 1.5f * unit, OverlayColors.Rgba(0, 0, 0, alpha), label, text);
                    ui.DrawText(textX, ty, row.Full ? OverlayColors.Rgba(255, 150, 50, alpha) : OverlayColors.Rgba(235, 225, 200, alpha), label, text);
                    top += step;
                }
            }
            finally { if (font.IsValid) ui.PopFont(); }
        }
        finally { ui.EndScreenDraw(); }
    }
}
