using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Helpers;
using Strange_Universe.Game.Systems;
using Strange_Universe;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Strange_Universe.Game.UI;

/// <summary>
/// Handles all drawing for the Galaxy Map overlay.
/// Operates entirely in screen space - no camera transform applied.
/// </summary>
public class GalaxyMapRenderer
{
    // -- Layout ------------------------------------------------------------
    private const int   PanelPadding   = 60;    // space between screen edge and map panel
    private const int   NodeRadius     = 8;
    private const int   CurrentRing    = 14;    // ring radius around current system
    private const int   SelectedRing   = 12;    // ring radius around selected system
    private const int   CloseBoxSize   = 32;
    private const int   CloseMargin    = 16;
    private const float LabelOffsetX   = 12f;
    private const float LabelOffsetY   = -8f;
    private const float LabelScale     = 0.65f; // render system names smaller than the base font

    // -- Colours -----------------------------------------------------------
    private static readonly Color BgColor         = new Color(4,  8, 20)  * 0.92f;
    private static readonly Color LineColor        = new Color(60, 90, 130) * 0.7f;
    private static readonly Color ReachableLineC   = new Color(80, 160, 220) * 0.55f;
    private static readonly Color NodeColor        = ToColor(MapPalette.Node);
    private static readonly Color CurrentColor     = ToColor(MapPalette.Current);
    private static readonly Color HoverColor       = ToColor(MapPalette.Hover);
    private static readonly Color SelectedColor    = ToColor(MapPalette.Selected);
    private static readonly Color LabelColor       = new Color(170, 190, 215);
    private static readonly Color CurrentLabelC    = new Color(140, 255, 160);
    private static readonly Color UndiscoveredC    = ToColor(MapPalette.Undiscovered);
    private static readonly Color CloseBgColor     = new Color(30,  20,  20);
    private static readonly Color CloseXColor      = new Color(220, 100, 80);
    private static readonly Color PanelBorderC     = new Color(60,  80, 120) * 0.8f;

    private readonly RenderService _renderService;
    private SpriteBatch _sb => _renderService.SpriteBatch;
    private Texture2D _pixel => _renderService.Pixel;
    private readonly SpriteFont  _font;

    // Computed each Draw call - shared between helpers
    private int    _panelX, _panelY, _panelW, _panelH;

    public GalaxyMapRenderer(SpriteFont font, GraphicsDevice graphicsDevice, RenderService renderService)
    {
        _font = font;
        _renderService = renderService;
    }

    // -- Public entry point ------------------------------------------------

    /// <summary>
    /// Draw the full overlay.  SpriteBatch must NOT have been begun - this method
    /// begins and ends its own batch (no transform, alpha blend).
    /// Returns the screen-space centre of each node so GalaxyMapInput can do hit tests.
    /// </summary>
    public Dictionary<string, Vector2> Draw(
        Universe universe,
        int screenW, int screenH,
        string hoveredId,
        string selectedId,
        double totalSeconds)
    {
        ComputeLayout(screenW, screenH);

        _renderService.Begin(BatchMode.ScreenAlpha);

        DrawBackground(screenW, screenH);

        // The map itself is clipped to the panel; it can be larger than that when zoomed in
        _renderService.Begin(BatchMode.ScreenAlpha, clip: PanelRect);
        var positions = ComputeNodeScreenPositions(universe);
        DrawConnections(universe, positions);
        DrawRouteLines(universe, positions);  // Draw route before nodes so it appears behind
        DrawNodes(universe, positions, hoveredId, selectedId, totalSeconds);
        DrawLabels(universe, positions);

        _renderService.Begin(BatchMode.ScreenAlpha);
        DrawJumpTargetHint(universe, selectedId, screenW, screenH);
        DrawCloseButton(screenW, screenH);

        return positions;
    }

    /// <summary>Returns the screen rect of the close (X) button.</summary>
    public Rectangle GetCloseButtonRect(int screenW, int screenH) =>
        new Rectangle(screenW - CloseMargin - CloseBoxSize,
                      CloseMargin,
                      CloseBoxSize, CloseBoxSize);

    /// <summary>Returns the screen rect of the clear route button.</summary>
    public Rectangle GetClearRouteButtonRect(int screenW, int screenH)
    {
        const int buttonWidth = 100;
        const int buttonHeight = 28;
        int x = screenW - PanelPadding - buttonWidth - 16;
        int y = screenH - PanelPadding - buttonHeight - 12;
        return new Rectangle(x, y, buttonWidth, buttonHeight);
    }

    // -- Layout helpers ----------------------------------------------------

    private void ComputeLayout(int screenW, int screenH)
    {
        _panelX = PanelPadding;
        _panelY = PanelPadding;
        _panelW = screenW - PanelPadding * 2;
        _panelH = screenH - PanelPadding * 2;
    }

    // -- View (zoom and position) -------------------------------------------

    /// <summary>Pixels per galaxy unit when the map opens: close enough that system names can be read.</summary>
    public const float DefaultZoom = 40f;
    public const float MinZoom = 3f;
    public const float MaxZoom = 150f;

    /// <summary>Below this zoom the systems are too close together on screen for their names to be read, so the names are not drawn.</summary>
    public const float LabelMinZoom = 20f;

    private const float ZoomPerStep = 1.15f;

    private float   _zoom = DefaultZoom;
    private Vector2 _viewCentre; // the galaxy position at the middle of the panel

    /// <summary>Centres the view on <paramref name="galaxyPosition"/> at the default, readable zoom.</summary>
    public void FocusOn(Vector2 galaxyPosition)
    {
        _viewCentre = galaxyPosition;
        _zoom = DefaultZoom;
    }

    /// <summary>Zooms in (positive <paramref name="steps"/>) or out by that many steps. The view stays centred on the same place.</summary>
    public void Zoom(float steps) => _zoom = Math.Clamp(_zoom * MathF.Pow(ZoomPerStep, steps), MinZoom, MaxZoom);

    /// <summary>Drags the map by <paramref name="screenDelta"/> pixels, moving the centre of the view the other way.</summary>
    public void Pan(Vector2 screenDelta) => _viewCentre -= screenDelta / _zoom;

    private Vector2 PanelCentre => new(_panelX + _panelW / 2f, _panelY + _panelH / 2f);

    /// <summary>The map panel as last drawn; the map is clipped to it, and only the systems inside it can be pointed at.</summary>
    public Rectangle PanelRect => new(_panelX, _panelY, _panelW, _panelH);

    private Vector2 GalaxyToScreen(Vector2 galaxy) => PanelCentre + (galaxy - _viewCentre) * _zoom;

    private Dictionary<string, Vector2> ComputeNodeScreenPositions(Universe universe)
    {
        var result = new Dictionary<string, Vector2>();
        foreach (var node in universe.StarSystemNodes)
            result[node.SystemId] = GalaxyToScreen(node.GalaxyPosition);
        return result;
    }

    // -- Draw helpers ------------------------------------------------------

    private void DrawBackground(int screenW, int screenH)
    {
        // Full-screen dark tint
        _sb.Draw(_pixel, new Rectangle(0, 0, screenW, screenH), new Color(0, 0, 0) * 0.70f);

        // Panel background
        _sb.Draw(_pixel, new Rectangle(_panelX, _panelY, _panelW, _panelH), BgColor);

        // Panel border
        const int b = 1;
        _sb.Draw(_pixel, new Rectangle(_panelX,              _panelY,               _panelW, b),      PanelBorderC);
        _sb.Draw(_pixel, new Rectangle(_panelX,              _panelY + _panelH - b, _panelW, b),      PanelBorderC);
        _sb.Draw(_pixel, new Rectangle(_panelX,              _panelY,               b, _panelH),      PanelBorderC);
        _sb.Draw(_pixel, new Rectangle(_panelX + _panelW - b, _panelY,              b, _panelH),      PanelBorderC);
    }

    private void DrawConnections(Universe universe, Dictionary<string, Vector2> positions)
    {
        string currentId  = universe.ActiveStarSystem.SystemId;
        var    connections = universe.ActiveStarSystem.SystemConnectionIds;

        foreach (var node in universe.StarSystemNodes)
        {
            if (!positions.TryGetValue(node.SystemId, out var fromPos)) continue;

            foreach (var connId in node.SystemConnectionIds)
            {
                // A connection is normally stored on both systems: draw it from the lower id only
                if (string.CompareOrdinal(node.SystemId, connId) > 0 && universe.Galaxy.FindById(connId)?.SystemConnectionIds.Contains(node.SystemId) == true) continue;

                if (!positions.TryGetValue(connId, out var toPos)) continue;

                // Reachable lines from current system are brighter
                bool reachable = node.SystemId == currentId || connId == currentId;
                DrawLine(fromPos, toPos, reachable ? ReachableLineC : LineColor);
            }
        }
    }

    private void DrawRouteLines(Universe universe, Dictionary<string, Vector2> positions)
    {
        if (universe.JumpRoute.Count == 0) return;

        // Draw lines connecting the route systems in sequence
        string currentId = universe.ActiveStarSystem.SystemId;
        var routeColor = new Color(255, 200, 80); // Bright yellow/orange for the route

        // First line: from current system to first route system
        if (positions.TryGetValue(currentId, out var currentPos) &&
            positions.TryGetValue(universe.JumpRoute[0], out var firstRoutePos))
        {
            DrawLine(currentPos, firstRoutePos, routeColor, 3f);
        }

        // Subsequent lines: between consecutive route systems
        for (int i = 0; i < universe.JumpRoute.Count - 1; i++)
        {
            if (positions.TryGetValue(universe.JumpRoute[i], out var fromPos) &&
                positions.TryGetValue(universe.JumpRoute[i + 1], out var toPos))
            {
                DrawLine(fromPos, toPos, routeColor, 3f);
            }
        }
    }

    /// <summary>How far outside the panel a system can be and still draw something inside it (its largest ring and the pulse).</summary>
    private const float NodeCullMargin = 24f;

    /// <summary>How far outside the panel a system's label can start and still reach into it.</summary>
    private const float LabelCullMargin = 200f;

    private void DrawNodes(Universe universe,
                           Dictionary<string, Vector2> positions,
                           string hoveredId,
                           string selectedId,
                           double totalSeconds)
    {
        string currentId  = universe.Player.CurrentStarSystemID;
        var    connections = universe.ActiveStarSystem.SystemConnectionIds;

        // Get the last system in the route to determine which systems are reachable next
        string lastRouteSystem = universe.JumpRoute.Count > 0 
            ? universe.JumpRoute[^1] 
            : currentId;
        var lastNode = universe.Galaxy.FindById(lastRouteSystem);
        var nextReachable = lastNode?.SystemConnectionIds ?? new HashSet<string>();

        foreach (var node in universe.StarSystemNodes)
        {
            if (!positions.TryGetValue(node.SystemId, out var pos) || !InPanel(pos, pos, NodeCullMargin)) continue;

            bool isCurrent  = node.SystemId == currentId;
            bool isSelected = node.SystemId == selectedId;
            bool isHovered  = node.SystemId == hoveredId;
            bool isInRoute = universe.JumpRoute.Contains(node.SystemId);
            bool isReachable = connections.Contains(node.SystemId) || 
                             (isInRoute ? false : nextReachable.Contains(node.SystemId));

            // Rings (drawn before the filled dot)
            if (isCurrent)
            {
                // Pulsing ring
                float pulse = 0.6f + 0.4f * MathF.Sin((float)totalSeconds * 2.5f);
                DrawRing(pos, CurrentRing, 2, CurrentColor * pulse);
            }

            if (isSelected)
                DrawRing(pos, SelectedRing, 2, SelectedColor);

            if (isHovered && !isCurrent)
                DrawRing(pos, NodeRadius + 4, 1, HoverColor * 0.9f);

            // A system someone is pushing into wears the challenger's colour as a ring, thicker the further it has got
            if (node.Discovered && universe.FactionRegistry.Find(node.ChallengerId) is { } challenger)
                DrawRing(pos, NodeRadius + 2, node.ChallengeStage, ToColor(challenger.MapColor));

            // Filled node circle (an empty system, once known, is a ring)
            Color ownerColor = node.Discovered && universe.FactionRegistry.OwnerOf(node.SystemId) is { } owner ? ToColor(owner.MapColor) : NodeColor;
            Color nodeCol = isCurrent  ? CurrentColor
                          : isSelected ? SelectedColor
                          : isHovered  ? HoverColor
                          : isReachable ? ownerColor
                          : node.Discovered ? ownerColor * 0.85f
                          : UndiscoveredC;

            int r = isCurrent ? NodeRadius + 3 : NodeRadius;
            if (node.Discovered && node.SystemType == SystemType.Empty)
                DrawRing(pos, r, 2, nodeCol);
            else
                DrawCircle(pos, r, nodeCol);
        }
    }

    private void DrawLabels(Universe universe, Dictionary<string, Vector2> positions)
    {
        if (_zoom < LabelMinZoom) return; // zoomed out too far to read them

        string currentId = universe.Player.CurrentStarSystemID;

        foreach (var node in universe.StarSystemNodes)
        {
            if (!node.Discovered && node.SystemId != currentId) continue;
            if (!positions.TryGetValue(node.SystemId, out var pos) || !InPanel(pos, pos, LabelCullMargin)) continue;

            bool isCurrent = node.SystemId == currentId;
            Color col      = isCurrent ? CurrentLabelC : LabelColor;

            _sb.DrawString(_font, node.DisplayName,
                new Vector2(pos.X + LabelOffsetX, pos.Y + LabelOffsetY),
                col, 0f, Vector2.Zero, LabelScale, SpriteEffects.None, 0f);
        }
    }

    private static Color ToColor(Rgba color) => new(color.R, color.G, color.B);

    private readonly Dictionary<string, int> _starportCounts = new();

    /// <summary>The number of planets with a spaceport in <paramref name="node"/>'s system. Worked out from the system's generation, once per system.</summary>
    private int StarportCount(StarSystemNode node)
    {
        if (!_starportCounts.TryGetValue(node.SystemId, out int count))
            _starportCounts[node.SystemId] = count = StarSystemGenerator.Generate(node, Universe.NebulaPoolSize).Planets.Count(p => p.Spaceport != null);
        return count;
    }

    /// <summary>The selected system's name, faction and number of starports, in the bottom left. What a system holds is hidden until it is discovered.</summary>
    private void DrawJumpTargetHint(Universe universe, string selectedId, int screenW, int screenH)
    {
        var selected = universe.Galaxy.FindById(selectedId);
        var muted = new Color(100, 130, 160);

        string[] lines;
        Color[] colors;
        if (selected == null)
        {
            lines = new[] { "No system selected" };
            colors = new[] { new Color(80, 90, 100) };
        }
        else
        {
            var owner = universe.FactionRegistry.OwnerOf(selected.SystemId);
            lines = new[]
            {
                selected.DisplayName,
                !selected.Discovered ? "Faction: Unknown" : $"Faction: {owner?.Name ?? "Independent"}",
                !selected.Discovered ? "Starports: Unknown" : $"Starports: {StarportCount(selected)}",
            };
            colors = new[] { SelectedColor, owner != null && selected.Discovered ? ToColor(owner.MapColor) : muted, muted };
        }

        float lineHeight = _font.MeasureString("A").Y + 4;
        float y = screenH - PanelPadding - lineHeight * lines.Length - 8;
        for (int i = 0; i < lines.Length; i++)
            _sb.DrawString(_font, lines[i], new Vector2(_panelX + 16, y + i * lineHeight), colors[i]);

        if (universe.JumpRoute.Count > 0)
            DrawClearRouteButton(screenW, screenH);
    }

    private void DrawClearRouteButton(int screenW, int screenH)
    {
        var rect = GetClearRouteButtonRect(screenW, screenH);

        // Button background
        _sb.Draw(_pixel, rect, new Color(40, 30, 30));

        // Border
        const int b = 1;
        Color borderColor = new Color(180, 80, 60);
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, rect.Width, b), borderColor);
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Bottom - b, rect.Width, b), borderColor);
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, b, rect.Height), borderColor);
        _sb.Draw(_pixel, new Rectangle(rect.Right - b, rect.Y, b, rect.Height), borderColor);

        // Button text
        const string text = "Clear Route";
        Vector2 textSize = _font.MeasureString(text);
        float scale = 0.6f;
        Vector2 scaledSize = textSize * scale;
        _sb.DrawString(_font, text,
            new Vector2(rect.X + (rect.Width - scaledSize.X) / 2f,
                        rect.Y + (rect.Height - scaledSize.Y) / 2f),
            new Color(220, 120, 100),
            0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawCloseButton(int screenW, int screenH)
    {
        var rect = GetCloseButtonRect(screenW, screenH);

        _sb.Draw(_pixel, rect, CloseBgColor);

        // Border
        const int b = 1;
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, rect.Width, b),           CloseXColor * 0.6f);
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Bottom - b, rect.Width, b),  CloseXColor * 0.6f);
        _sb.Draw(_pixel, new Rectangle(rect.X, rect.Y, b, rect.Height),          CloseXColor * 0.6f);
        _sb.Draw(_pixel, new Rectangle(rect.Right - b, rect.Y, b, rect.Height),  CloseXColor * 0.6f);

        // "X" label centred
        const string x = "X";
        Vector2 xSz = _font.MeasureString(x);
        _sb.DrawString(_font, x,
            new Vector2(rect.X + (rect.Width  - xSz.X) / 2f,
                        rect.Y + (rect.Height - xSz.Y) / 2f),
            CloseXColor);
    }

    // -- Pixel-art primitives ----------------------------------------------

    /// <summary>Whether anything drawn within <paramref name="margin"/> pixels of the box from <paramref name="a"/> to <paramref name="b"/> can show in the panel.</summary>
    private bool InPanel(Vector2 a, Vector2 b, float margin)
    {
        var panel = PanelRect;
        return Math.Max(a.X, b.X) + margin >= panel.Left && Math.Min(a.X, b.X) - margin <= panel.Right
            && Math.Max(a.Y, b.Y) + margin >= panel.Top && Math.Min(a.Y, b.Y) - margin <= panel.Bottom;
    }

    /// <summary>A line as one stretched sprite, however long it is. Lines that cannot show in the panel are not drawn.</summary>
    private void DrawLine(Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        if (!InPanel(a, b, thickness)) return;

        Vector2 edge = b - a;
        float length = edge.Length();
        if (length < 0.1f) return;

        float angle = MathF.Atan2(edge.Y, edge.X);

        _sb.Draw(_pixel,
            new Rectangle((int)a.X, (int)a.Y, (int)length, (int)thickness),
            null,
            color,
            angle,
            new Vector2(0, 0.5f),
            Microsoft.Xna.Framework.Graphics.SpriteEffects.None,
            0);
    }

    /// <summary>Filled square standing in for a circle node.</summary>
    private void DrawCircle(Vector2 centre, int radius, Color color)
    {
        // Approximate filled circle with pixel-level scanlines
        int r = radius;
        for (int y = -r; y <= r; y++)
        {
            int hw = (int)MathF.Sqrt(r * r - y * y);
            _sb.Draw(_pixel,
                new Rectangle((int)centre.X - hw, (int)centre.Y + y, hw * 2 + 1, 1),
                color);
        }
    }

    /// <summary>Hollow ring (1-pixel-thick approximated circle outline).</summary>
    private void DrawRing(Vector2 centre, int radius, int thickness, Color color)
    {
        for (int t = 0; t < thickness; t++)
        {
            int r = radius + t;
            // Sample the circle at enough points to avoid gaps
            int steps = Math.Max(32, r * 4);
            for (int i = 0; i < steps; i++)
            {
                float angle = MathF.Tau * i / steps;
                int px = (int)(centre.X + MathF.Cos(angle) * r);
                int py = (int)(centre.Y + MathF.Sin(angle) * r);
                _sb.Draw(_pixel, new Rectangle(px, py, 1, 1), color);
            }
        }
    }

    // The pixel and SpriteBatch are shared and owned by RenderService.
    public void Dispose() { }
}
