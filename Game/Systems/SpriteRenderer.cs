using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.UI;
using Strange_Universe.Game.NavSystem;
using Strange_Universe;
using System;
using System.Collections.Generic;
using Strange_Universe.Game.Entities.ShipParts;

namespace Strange_Universe.Game.Systems;

/// <summary>
/// All SpriteBatch draw calls are funnelled through this class.
/// Game logic never calls any drawing API directly.
/// </summary>
public class SpriteRenderer
{
    /// <summary>Minimap colors for NPCs: hostile to the player, aggressive, defensive.</summary>
    internal static readonly Color HostileShipColor    = new(255, 60, 60);
    internal static readonly Color AggressiveShipColor = new(255, 220, 60);
    internal static readonly Color DefensiveShipColor  = new(80, 140, 255);

    /// <summary>Red for a ship that is hostile to the player, otherwise yellow if its current task is aggressive and blue if it is defensive.</summary>
    internal static Color NpcMinimapColor(Ship npc, Ship player)
    {
        if (npc.TreatsAsHostile(player))
            return HostileShipColor;

        var task = npc.Navigator.ActiveTask;
        var disposition = task is AlertTask alert ? alert.Response : task?.Disposition ?? TaskDisposition.Defensive;
        return disposition == TaskDisposition.Aggressive ? AggressiveShipColor : DefensiveShipColor;
    }

    private readonly AssetService _assets;
    private readonly RenderService _renderService;
    private readonly Camera _camera;
    private SpriteBatch _spriteBatch => _renderService.SpriteBatch;
    private Texture2D _pixel => _renderService.Pixel;
    private readonly SpriteFont            _font;       // Font for HUD text

    /// <summary>Render-side ship hit visuals (shield flares, hull debris).</summary>
    public ShipImpactEffects ImpactEffects { get; } = new();

    public SpriteRenderer(SpriteFont font, AssetService assets, RenderService renderService, Camera camera)
    {
        _font        = font;
        _assets = assets;
        _renderService = renderService;
        _camera = camera;
    }

    // -- World-space pass (SpriteBatch already began with camera matrix) ------

    private const double NebulaFadeSeconds = 1.5;
    private readonly Dictionary<string, double> _nebulaSeenAt = new();

    /// <summary>
    /// Draws an infinite scrolling nebula background using a seamless tileable texture.
    /// The nebula appears endless in all directions with parallax scrolling.
    /// </summary>
    public void DrawNebula(string nebulaId, int screenWidth, int screenHeight, 
                          Vector2 cameraPos, float cameraZoom, bool debugMode = false)
    {
        // A nebula is generated in the background, so it may appear a few seconds after the system does: fade it in rather than pop.
        if (!_assets.TryGet(nebulaId, out var tex) || tex is null) return;
        double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        if (!_nebulaSeenAt.TryGetValue(nebulaId, out double seenAt))
            _nebulaSeenAt[nebulaId] = seenAt = now;
        Color tint = Color.White * (float)Math.Clamp((now - seenAt) / NebulaFadeSeconds, 0.0, 1.0);

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        int textureSize = tex.Width; // Should be 4096 from Nebula.Size

        // Apply parallax (slower movement than camera for depth)
        const float parallax = Strange_Universe.Game.Entities.Nebula.ParallaxFactor;
        float parallaxOffsetX = cameraPos.X * parallax;
        float parallaxOffsetY = cameraPos.Y * parallax;

        // Calculate how large the texture should appear in screen space
        float screenTextureSize = textureSize * 2.0f; // Each tile covers this many screen pixels

        // Calculate which tiles we need to draw to cover the screen
        int startTileX = (int)Math.Floor(parallaxOffsetX / screenTextureSize);
        int endTileX = (int)Math.Ceiling((parallaxOffsetX + screenWidth) / screenTextureSize);
        int startTileY = (int)Math.Floor(parallaxOffsetY / screenTextureSize);
        int endTileY = (int)Math.Ceiling((parallaxOffsetY + screenHeight) / screenTextureSize);

        // Draw tiles to cover the screen
        for (int tileX = startTileX; tileX <= endTileX; tileX++)
        {
            for (int tileY = startTileY; tileY <= endTileY; tileY++)
            {
                // Calculate screen-space position for this tile
                float screenX = tileX * screenTextureSize - parallaxOffsetX;
                float screenY = tileY * screenTextureSize - parallaxOffsetY;

                // Convert screen position to world position for camera transform
                // The camera transform will be applied by SpriteBatch, so we need to
                // "undo" it by calculating where in world space this screen pixel maps to
                float worldX = cameraPos.X - (screenWidth / 2f / cameraZoom) + (screenX / cameraZoom);
                float worldY = cameraPos.Y - (screenHeight / 2f / cameraZoom) + (screenY / cameraZoom);

                // World size for this tile (compensate for zoom)
                float worldTileSize = screenTextureSize / cameraZoom;

                _spriteBatch.Draw(tex,
                    new Rectangle((int)worldX, (int)worldY, 
                                 (int)worldTileSize, (int)worldTileSize),
                    null, // Use entire texture
                    tint,
                    0f,
                    Vector2.Zero,
                    SpriteEffects.None,
                    0f);
            }
        }
    }

    public void DrawBackgroundStars(IReadOnlyList<BackgroundStar> stars,
                                     int screenWidth, int screenHeight, Vector2 cameraPos,
                                     float cameraZoom, int layer)
    {
        // Background stars render in screen space and maintain constant appearance
        // regardless of zoom level. They provide atmosphere without cluttering the view.

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        // Define the base tile size for background stars (matches typical screen resolution)
        const float tileWidth = BackgroundTile.Width;
        const float tileHeight = BackgroundTile.Height;

        float parallax = 0.08f;

        // Apply parallax to camera position for depth effect
        float parallaxOffsetX = cameraPos.X * parallax;
        float parallaxOffsetY = cameraPos.Y * parallax;

        // Calculate which tiles to draw based on screen space with parallax
        // We always tile to cover the screen, not the world
        int startTileX = (int)Math.Floor(parallaxOffsetX / tileWidth);
        int endTileX = (int)Math.Ceiling((parallaxOffsetX + screenWidth) / tileWidth);
        int startTileY = (int)Math.Floor(parallaxOffsetY / tileHeight);
        int endTileY = (int)Math.Ceiling((parallaxOffsetY + screenHeight) / tileHeight);

        // Draw stars in each tile needed to cover the screen
        for (int tileX = startTileX; tileX <= endTileX; tileX++)
        {
            for (int tileY = startTileY; tileY <= endTileY; tileY++)
            {
                // Calculate tile offset
                float tileOffsetX = tileX * tileWidth;
                float tileOffsetY = tileY * tileHeight;

                // Mirror tiles for visual variety (checkerboard pattern)
                bool mirrorX = (tileX % 2) != 0;
                bool mirrorY = (tileY % 2) != 0;

                foreach (var star in stars)
                {
                    if (star.Layer != layer) continue;

                    // Calculate star position within the tile
                    float starX = star.Position.X;
                    float starY = star.Position.Y;

                    // Apply mirroring
                    if (mirrorX) starX = tileWidth - starX;
                    if (mirrorY) starY = tileHeight - starY;

                    // Calculate screen-space position with parallax
                    float screenX = tileOffsetX + starX - parallaxOffsetX;
                    float screenY = tileOffsetY + starY - parallaxOffsetY;

                    // Convert screen position to world position to work with camera transform
                    // The camera transform will be applied by SpriteBatch, so we need to
                    // "undo" it by calculating where in world space this screen pixel maps to
                    float worldX = cameraPos.X - (screenWidth / 2f / cameraZoom) + (screenX / cameraZoom);
                    float worldY = cameraPos.Y - (screenHeight / 2f / cameraZoom) + (screenY / cameraZoom);

                    Vector2 worldPos = new Vector2(worldX, worldY);

                    byte bright = (byte)(star.Brightness * 255f);

                    // Keep star size constant in screen space
                    float worldSize = star.Size / cameraZoom;
                    int size = (int)Math.Max(1, worldSize);

                    _spriteBatch.Draw(_pixel,
                        new Rectangle((int)worldPos.X, (int)worldPos.Y, size, size),
                        new Color(bright, bright, bright));
                }
            }
        }
    }

    /// <summary>Draws any entity that has a position, rotation, scale, and texture ID.</summary>
    public void DrawEntity(string textureId, Vector2 position, float rotation, float radius)
    {
        if (!_assets.TryGet(textureId, out var tex) || tex is null) return;

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        float scale = radius * 2f / Math.Max(tex.Width, tex.Height);
        var origin  = new Vector2(tex.Width * 0.5f, tex.Height * 0.5f);

        _spriteBatch.Draw(tex, position, null, Color.White,
            rotation, origin, scale, SpriteEffects.None, 0f);
    }

    /// <summary>
    /// Targeting brackets around a targeted ship, sized to the sprite that is drawn for it (not its collision radius, which is smaller).
    /// </summary>
    public void DrawTargetIndicator(Ship ship) =>
        DrawTargetBrackets(ship.Position, ship.Radius * ShipSpriteHalfExtent * ship.ShipType.Appearance.SpriteScale);

    /// <summary>Targeting brackets around a planet targeted for landing, sized to the planet as drawn.</summary>
    public void DrawTargetIndicator(Planet planet) => DrawTargetBrackets(planet.Position, planet.Radius);

    /// <summary>A ship sprite is drawn <c>radius * 2.2 * SpriteScale</c> wide, so half of that from its centre.</summary>
    private const float ShipSpriteHalfExtent = 1.1f;

    private static readonly Color TargetColor = new(170, 215, 255);

    /// <summary>
    /// The targeting brackets: <paramref name="halfExtent"/> is how far the target's drawn size reaches from its centre, and the brackets sit a small margin
    /// outside it. Each of the four corners is a chamfered bracket drawn twice, an inner line and, just outside it, a fainter outer line, like the
    /// targeting overlay of a starship's viewscreen. Line widths and gaps keep the same size on screen at any zoom.
    /// </summary>
    private void DrawTargetBrackets(Vector2 position, float halfExtent)
    {
        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        float zoom = Math.Max(_camera.Zoom, 0.01f);
        float inner = halfExtent + 8f / zoom;
        float outer = inner + 4f / zoom;

        DrawBrackets(position, inner, armFraction: 0.34f, TargetColor * 0.28f, 1.6f / zoom);
        DrawBrackets(position, outer, armFraction: 0.34f, TargetColor * 0.14f, 1.1f / zoom);
    }

    /// <summary>The four corner brackets of a square of half-size <paramref name="half"/>, each an arm, a diagonal cut across the corner, and an arm.</summary>
    private void DrawBrackets(Vector2 center, float half, float armFraction, Color color, float thickness)
    {
        float arm = half * 2f * armFraction;
        float cut = arm * 0.3f; // how far the diagonal cuts into the corner along each side

        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                Vector2 P(float x, float y) => center + new Vector2(sx * x, sy * y);

                var armEndA   = P(half, half - arm);
                var cutStartA = P(half, half - cut);
                var cutEndB   = P(half - cut, half);
                var armEndB   = P(half - arm, half);

                DrawWorldLine(armEndA, cutStartA, color, thickness);
                DrawWorldLine(cutStartA, cutEndB, color, thickness);
                DrawWorldLine(cutEndB, armEndB, color, thickness);
            }
        }
    }

    /// <summary>A straight line segment in world space, a little longer than its ends so joined segments leave no gap.</summary>
    private void DrawWorldLine(Vector2 from, Vector2 to, Color color, float thickness)
    {
        Vector2 delta = to - from;
        float length = delta.Length();
        if (length < 0.0001f) return;

        float angle = MathF.Atan2(delta.Y, delta.X);
        Vector2 direction = delta / length;
        Vector2 start = from - direction * (thickness * 0.5f);

        _spriteBatch.Draw(_pixel, start, null, color, angle, new Vector2(0f, 0.5f),
            new Vector2(length + thickness, thickness), SpriteEffects.None, 0f);
    }

    private static readonly Color HudMessageColor = new(255, 140, 0);

    /// <summary>Draws the HUD's timed message centred near the bottom of the screen, fading out over its last second.</summary>
    public void DrawMessage(HudMessageService hud, int screenWidth, int screenHeight)
    {
        if (hud.Remaining <= 0f || string.IsNullOrEmpty(hud.Message)) return;

        _renderService.Begin(BatchMode.ScreenAlpha);
        float alpha = hud.Remaining < 1f ? hud.Remaining : 1f;
        Vector2 size = _font.MeasureString(hud.Message);
        _spriteBatch.DrawString(_font, hud.Message,
            new Vector2((screenWidth - size.X) / 2f, screenHeight - size.Y - 40f), HudMessageColor * alpha);
    }

    public void DrawStar(Star star) =>
        DrawEntity(star.Id, star.Position, 0f, star.Radius);

    public void DrawPlanet(Planet planet) =>
        DrawEntity(planet.Id, planet.Position, planet.Rotation, planet.Radius);

    public void DrawAsteroid(Asteroid asteroid)
    {
        // A destroyed asteroid lingers only to play out its debris.
        if (!asteroid.IsDestroyed)
            DrawEntity(asteroid.TextureId, asteroid.Position, asteroid.Rotation, asteroid.Radius);

        foreach (var shard in asteroid.Shards)
            DrawShard(shard);
    }

    /// <summary>Draws a single asteroid fragment, fading out as it expires.</summary>
    private void DrawShard(AsteroidShard shard)
    {
        if (!_assets.TryGet(shard.TextureId, out var tex) || tex is null) return;

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        float scale = shard.Radius * 2f / Math.Max(tex.Width, tex.Height);
        var origin  = new Vector2(tex.Width * 0.5f, tex.Height * 0.5f);

        _spriteBatch.Draw(tex, shard.Position, null, Color.White * shard.Alpha,
            shard.Rotation, origin, scale, SpriteEffects.None, 0f);
    }

    public void DrawPlayer(Player player) => DrawShip(player);

    public void DrawNPC(Nonplayer npc) => DrawShip(npc);

    private void DrawShip(Ship ship)
    {
        string type = ship.ShipType.ShipTypeName;
        if (_assets.TryGet(type, out var hullTexture) && hullTexture != null)
        {
            float half = ship.Radius * 2.2f * ship.ShipType.Appearance.SpriteScale; // half the picture's width
            float scale = half * 2f / ShipHull.Size;
            var origin = new Vector2(ShipHull.Size * 0.5f, ShipHull.Size * 0.5f);
            var star = NearestStar(ship);

            _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

            // Shadow: the hull again, dark, pushed away from the nearest star.
            if (star != null)
            {
                Vector2 away = ship.Position - star.Position;
                if (away != Vector2.Zero) away.Normalize();
                _spriteBatch.Draw(hullTexture, ship.Position + away * half * 0.08f, HullPicture(0), Color.Black * 0.4f,
                                  ship.Rotation, origin, scale, SpriteEffects.None, 0f);
            }

            DrawFlames(ship, type, half);

            // Lit from the nearest star: the hull pictures are lit from 16 directions around the ship, so the two either side of the star's direction (in
            // the ship's own frame) are blended.
            Vector2 toLight = star != null ? star.Position - ship.Position : new Vector2(-0.45f, -0.55f);
            float turns = (MathF.Atan2(toLight.Y, toLight.X) - ship.Rotation) / MathHelper.TwoPi;
            float position = (turns - MathF.Floor(turns)) * ShipHull.LightAngles;
            int first = (int)position % ShipHull.LightAngles;
            float blend = position - MathF.Floor(position);

            _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());
            _spriteBatch.Draw(hullTexture, ship.Position, HullPicture(first), Color.White,
                              ship.Rotation, origin, scale, SpriteEffects.None, 0f);
            if (blend > 0.01f)
                _spriteBatch.Draw(hullTexture, ship.Position, HullPicture((first + 1) % ShipHull.LightAngles), Color.White * blend,
                                  ship.Rotation, origin, scale, SpriteEffects.None, 0f);

            DrawDamage(ship, type, half);
        }

        DrawShipImpacts(ship);
    }

    /// <summary>The part of a ship's strip of pictures lit from direction <paramref name="light"/>.</summary>
    private static Rectangle HullPicture(int light) => new(light * ShipHull.Size, 0, ShipHull.Size, ShipHull.Size);

    private const int ScorchMarks = 14;

    /// <summary>
    /// Scorch marks on the hull, one more for each 1/<see cref="ScorchMarks"/> of the hull lost. They are always in the same places for a given ship, so
    /// damage accumulates rather than flickering about; badly damaged ships also glow where the hull is burning through.
    /// </summary>
    private void DrawDamage(Ship ship, string type, float half)
    {
        int marks = (int)MathF.Ceiling((1f - ship.CurrentHullPercentage / 100f) * ScorchMarks - 0.001f);
        if (marks <= 0) return;
        if (!_assets.TryGetHull(type, out var hull) || !_assets.TryGet(AssetService.ScorchId, out var scorch) || scorch == null) return;

        // The same marks for the same ship, in picture coordinates.
        var rng = new Random(StringComparer.Ordinal.GetHashCode(ship.Id ?? type));
        var positions = new List<(Vector2 Point, float Size, float Turn)>();
        for (int i = 0; i < ScorchMarks; i++)
        {
            Vector2 point = Vector2.Zero;
            for (int tries = 0; tries < 30; tries++)
            {
                point = new Vector2((float)rng.NextDouble() * 1.8f - 0.9f, (float)rng.NextDouble() * 1.6f - 0.8f);
                if (hull.Covers(point)) break;
            }
            positions.Add((point, 0.1f + (float)rng.NextDouble() * 0.12f, (float)rng.NextDouble() * MathHelper.TwoPi));
        }

        float cos = MathF.Cos(ship.Rotation), sin = MathF.Sin(ship.Rotation);
        var origin = new Vector2(scorch.Width * 0.5f, scorch.Height * 0.5f);
        Vector2 At(Vector2 p) { p *= half; return ship.Position + new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos); }

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());
        for (int i = 0; i < marks && i < ScorchMarks; i++)
        {
            var (point, size, turn) = positions[i];
            _spriteBatch.Draw(scorch, At(point), null, Color.White * 0.6f, ship.Rotation + turn, origin,
                              size * half * 2f / scorch.Width, SpriteEffects.None, 0f);
        }

        if (ship.CurrentHullPercentage >= 40f) return;

        _renderService.Begin(BatchMode.WorldAdditive, _camera.GetTransformMatrix());
        float time = (float)(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
        int embers = Math.Min(marks, 1 + (int)((40f - ship.CurrentHullPercentage) / 8f));
        for (int i = 0; i < embers; i++)
        {
            float glow = 0.5f + 0.5f * MathF.Sin(time * (3f + i) + i * 2.1f);
            _spriteBatch.Draw(_pixel, At(positions[i].Point), null, new Color(255, 120, 40) * (0.25f + 0.4f * glow), 0f,
                              new Vector2(0.5f, 0.5f), new Vector2(3f, 3f), SpriteEffects.None, 0f);
        }
    }

    private static Star NearestStar(Ship ship)
    {
        Star nearest = null;
        float best = float.MaxValue;
        var stars = ship.StarSystem?.Stars;
        if (stars == null) return null;

        foreach (var star in stars)
        {
            float d = Vector2.DistanceSquared(star.Position, ship.Position);
            if (d < best) { best = d; nearest = star; }
        }
        return nearest;
    }

    /// <summary>One flame behind each engine, as long as the ship's <see cref="Ship.ThrustLevel"/>, flickering a little so it never looks still.</summary>
    private void DrawFlames(Ship ship, string type, float half)
    {
        if (ship.ThrustLevel <= 0.02f) return;
        if (!_assets.TryGetHull(type, out var hull) || !_assets.TryGet(AssetService.FlameId, out var flame) || flame == null) return;

        _renderService.Begin(BatchMode.WorldAdditive, _camera.GetTransformMatrix());

        float time = (float)(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
        float cos = MathF.Cos(ship.Rotation), sin = MathF.Sin(ship.Rotation);
        var origin = new Vector2(flame.Width * 0.5f, 0f);

        for (int i = 0; i < hull.Engines.Length; i++)
        {
            float flicker = 0.9f + 0.1f * MathF.Sin(time * 47f + i * 1.9f) * MathF.Sin(time * 31f + i * 0.7f + ship.Position.X * 0.01f);
            float length = half * 0.95f * ship.ThrustLevel * flicker;
            float width = half * 0.17f * (0.6f + 0.4f * ship.ThrustLevel);

            Vector2 local = hull.Engines[i] * half;
            Vector2 at = ship.Position + new Vector2(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);

            _spriteBatch.Draw(flame, at, null, Color.White, ship.Rotation + MathHelper.PiOver2, origin,
                              new Vector2(width / flame.Width, length / flame.Height), SpriteEffects.None, 0f);
        }
    }

    /// <summary>
    /// Draws a ship's active hit visuals: shield flares, hull scorch flashes and
    /// blasted hull fragments.
    /// </summary>
    private void DrawShipImpacts(Ship ship)
    {
        var fx = ImpactEffects.For(ship);
        if (fx.IsEmpty) return;

        _renderService.Begin(BatchMode.WorldAlpha, _camera.GetTransformMatrix());

        foreach (var impact in fx.Impacts)
        {
            if (impact.ShieldHit)
                DrawShieldArc(ship, impact);
            else
                DrawHullFlash(impact);
        }

        foreach (var debris in fx.Debris)
        {
            float size = Math.Max(1f, debris.Size);

            _spriteBatch.Draw(_pixel, debris.Position, null,
                debris.Color * debris.Alpha,
                debris.Rotation,
                new Vector2(0.5f, 0.5f),
                new Vector2(size, size),
                SpriteEffects.None, 0f);
        }
    }

    /// <summary>
    /// Draws a curved glow hugging the shield surface, brightest at the point of
    /// impact and tapering toward the edges of the arc.
    /// </summary>
    private void DrawShieldArc(Ship ship, ShipImpact impact)
    {
        const int Segments = 18;

        // Flares outward slightly then fades as it dissipates.
        float expand = 1f + impact.Progress * 0.12f;
        float alpha  = impact.Alpha * impact.Alpha;

        // The bubble follows the hull's outline: its reach at each angle comes from the generated hull, circular if there is none.
        _assets.TryGetHull(ship.ShipType.ShipTypeName, out var hull);
        float half = ship.Radius * 2.2f * ship.ShipType.Appearance.SpriteScale;
        float RadiusAt(float worldAngle) =>
            (hull != null ? hull.ShieldRadiusAt(worldAngle - ship.Rotation) * half : impact.Radius) * expand;

        float step = (impact.ArcWidth * 2f) / Segments;
        float start = impact.Angle - impact.ArcWidth;

        for (int i = 0; i < Segments; i++)
        {
            float a1 = start + step * i;
            float a2 = start + step * (i + 1);

            // Taper toward the arc edges so the flare peaks at the impact point.
            float mid   = (a1 + a2) * 0.5f;
            float t     = Math.Abs(mid - impact.Angle) / Math.Max(impact.ArcWidth, 0.0001f);
            float taper = 1f - (t * t);

            if (taper <= 0.01f) continue;

            Vector2 p1 = ship.Position + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * RadiusAt(a1);
            Vector2 p2 = ship.Position + new Vector2(MathF.Cos(a2), MathF.Sin(a2)) * RadiusAt(a2);

            // Wide soft band underneath, tight bright core on top.
            DrawLineF(p1, p2, impact.Color * (alpha * taper * 0.35f), 7f);
            DrawLineF(p1, p2, impact.Color * (alpha * taper), 2.5f);
        }
    }

    /// <summary>Draws the brief scorch flash left by an unshielded hit.</summary>
    private void DrawHullFlash(ShipImpact impact)
    {
        float size  = impact.Radius * (1f + impact.Progress);
        float alpha = impact.Alpha * impact.Alpha;

        _spriteBatch.Draw(_pixel, impact.Position, null,
            impact.Color * alpha,
            impact.Angle,
            new Vector2(0.5f, 0.5f),
            new Vector2(size, size),
            SpriteEffects.None, 0f);
    }

    /// <summary>
    /// Draws a line between two points at sub-pixel precision. Used for smooth
    /// curves where the integer-rectangle overload would leave gaps.
    /// </summary>
    private void DrawLineF(Vector2 start, Vector2 end, Color color, float thickness)
    {
        Vector2 edge = end - start;
        float length = edge.Length();
        if (length <= 0.0001f) return;

        float angle = MathF.Atan2(edge.Y, edge.X);

        _spriteBatch.Draw(_pixel, start, null, color, angle,
            new Vector2(0f, 0.5f),
            new Vector2(length, thickness),
            SpriteEffects.None, 0f);
    }

    // -- HUD pass (no camera transform) ---------------------------------------

    public void DrawSpeedBar(Player player, int screenWidth, int screenHeight, float maxSpeed)
    {
        _renderService.Begin(BatchMode.ScreenAlpha);

        // Speed bar in bottom-left
        float speed     = player.Speed;
        float barW      = 140;
        float barH      = 8;
        float barX      = 14;
        float barY      = screenHeight - 26f;

        _spriteBatch.Draw(_pixel, new Rectangle((int)barX, (int)barY, (int)barW, (int)barH),
            Color.White * 0.2f);
        float fill = Math.Min(1f, speed / maxSpeed);
        var fillColor = Color.Lerp(new Color(60, 200, 80), new Color(255, 80, 40), fill);
        _spriteBatch.Draw(_pixel,
            new Rectangle((int)barX, (int)barY, (int)(barW * fill), (int)barH),
            fillColor * 0.8f);
    }

    // -- HUD ---------------------------------------------------------------

    public void DrawHud(Universe universe, int screenWidth, int screenHeight)
    {
        _renderService.Begin(BatchMode.ScreenAlpha);

        const int MapSize = 180;
        const int Margin  = 14;
        const int Border  = 1;

        int   mapLeft   = screenWidth - MapSize - Margin;
        int   mapTop    = Margin;
        int   hudPanelHeight = screenHeight - (Margin * 2); // Extend to bottom with same margin
        float halfMap   = MapSize * 0.5f;
        float scale     = halfMap / universe.ActiveStarSystem.SystemRadius;   // world unit ? minimap pixel

        // -- Local helpers ----------------------------------------------------

        // Converts a world-space position to a screen-space position on the minimap.
        Vector2 WorldToMap(Vector2 world) => new(
            mapLeft + halfMap + world.X * scale,
            mapTop  + halfMap + world.Y * scale);

        // Draws a square dot centred on screenPos, clipped to the map bounds.
        void Dot(Vector2 screenPos, int size, Color color)
        {
            int x = (int)screenPos.X - size / 2;
            int y = (int)screenPos.Y - size / 2;
            if (x + size <= mapLeft || x >= mapLeft + MapSize) return;
            if (y + size <= mapTop  || y >= mapTop  + MapSize) return;
            _spriteBatch.Draw(_pixel, new Rectangle(x, y, size, size), color);
        }

        // Draws a filled round dot of the given radius (in pixels) centred on screenPos, one pixel at a time so it stays round at tiny sizes.
        void Disc(Vector2 screenPos, float radius, Color color)
        {
            int reach = (int)MathF.Ceiling(radius);
            float limit = radius * radius + 1.2f; // the +1.2 rounds the edge pixels the way a pixel disc looks right
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                    if (dx * dx + dy * dy <= limit)
                        Dot(new Vector2((int)screenPos.X + dx, (int)screenPos.Y + dy), 1, color);
        }

        // -- HUD Panel Background ---------------------------------------------
        _spriteBatch.Draw(_pixel,
            new Rectangle(mapLeft, mapTop, MapSize, hudPanelHeight),
            new Color(0, 5, 18) * 0.84f);

        // -- Minimap Background (darker inset within panel) ------------------
        _spriteBatch.Draw(_pixel,
            new Rectangle(mapLeft, mapTop, MapSize, MapSize),
            new Color(0, 5, 18) * 0.95f);

        // -- Asteroids (drawn first - smallest, dimmest) -------------------
        foreach (var asteroid in universe.ActiveStarSystem.Asteroids)
            Dot(WorldToMap(asteroid.Position), 1, new Color(85, 85, 90, 170));

        // -- Planets -------------------------------------------------------
        foreach (var planet in universe.ActiveStarSystem.Planets)
        {
            // A small round disc with a dark center pixel, so planets read as round bodies and cannot be mistaken for the solid square dots of ships
            Vector2 planetMap = WorldToMap(planet.Position);
            if (ReferenceEquals(planet, universe.Player.DockTarget))
                Disc(planetMap, 5.5f, new Color(80, 255, 220) * 0.8f); // halo around the spaceport targeted for docking
            Disc(planetMap, 2f, ProceduralHelpers.PlanetMinimapColor(planet.Type));
            Dot(planetMap, 1, new Color(0, 5, 18));
        }

        // Stars
        foreach (var star in universe.ActiveStarSystem.Stars)
        {
            Vector2 starMap = WorldToMap(star.Position);
            Disc(starMap, 4.5f, ProceduralHelpers.StarColors[star.ColorIndex] * 0.55f);   // soft outer glow
            Disc(starMap, 2.5f, ProceduralHelpers.StarColors[star.ColorIndex]);            // coloured body
            Disc(starMap, 1.2f, Color.White * 0.90f);          // bright core
        }

        // -- Player --------------------------------------------------------
            Vector2 playerMap = WorldToMap(universe.Player.Position);
            Dot(playerMap, 4, new Color(55, 215, 255));                // cyan body

            // Heading pip - white dot ahead of the player indicating facing direction
            Vector2 pip = playerMap + universe.Player.Forward * 5f;
            Dot(pip, 2, Color.White);

        // -- NPCs ----------------------------------------------------------
        foreach (var npc in universe.ActiveStarSystem.Npcs)
        {
            Vector2 npcMap = WorldToMap(npc.Position);
            Dot(npcMap, 3, NpcMinimapColor(npc, universe.Player));
        }

        // -- Target Highlight -----------------------------------------------------
        if (universe.Player.Target != null && universe.Player.IsTargetValid(universe.Player.Target))
        {
            Vector2 targetMap = WorldToMap(universe.Player.Target.Position);

            // Draw pulsing highlight rings around the target
            float pulseTime = (float)(DateTime.Now.Millisecond / 1000.0);
            float pulse = 0.5f + 0.5f * MathF.Sin(pulseTime * MathF.PI * 4f); // Pulse between 0.5 and 1.0

            // Outer ring (larger, dimmer)
            Dot(targetMap, 10, new Color(255, 50, 50) * (0.3f + pulse * 0.3f));
            // Middle ring
            Dot(targetMap, 8, new Color(255, 100, 100) * (0.5f + pulse * 0.3f));
            // Inner highlight (brightest)
            Dot(targetMap, 6, new Color(255, 150, 150) * (0.7f + pulse * 0.3f));
        }

        // -- Minimap Border (drawn to separate minimap from HUD info) ----
        Color border = Color.White * 0.30f;
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,              mapTop,                    MapSize, Border),  border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,              mapTop + MapSize - Border, MapSize, Border),  border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,              mapTop,                    Border,  MapSize), border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft + MapSize - Border, mapTop,              Border,  MapSize), border);

        // -- HUD Panel Border (outer border for entire panel) ------------
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,                      mapTop,                             MapSize, Border),           border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,                      mapTop + hudPanelHeight - Border,   MapSize, Border),           border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft,                      mapTop,                             Border,  hudPanelHeight),   border);
        _spriteBatch.Draw(_pixel, new Rectangle(mapLeft + MapSize - Border,   mapTop,                             Border,  hudPanelHeight),   border);

        // -- HUD Content Layout ----------------------------------------------
        int currentY = mapTop + MapSize + 12;
        const int SectionSpacing = 3;
        const int BarHeight = 12;
        const int BarSpacing = 8;
        const int ContentMargin = 10;
        const int DividerMargin = 8;
        const float FontScale = 0.6f; // Reduce font size to 60%

        // Helper to draw a horizontal divider line
        void DrawDivider(int y)
        {
            int dividerWidth = MapSize - (DividerMargin * 2);
            int dividerX = mapLeft + DividerMargin;
            _spriteBatch.Draw(_pixel, new Rectangle(dividerX, y, dividerWidth, 1), new Color(60, 80, 100, 150));
        }

        // Helper to draw a status bar
        void DrawBar(string label, float currentValue, float maxValue, Color barColor, int y)
        {
            int barWidth = MapSize - (ContentMargin * 2);
            int barX = mapLeft + ContentMargin;

            // Draw label with scaled font
            _spriteBatch.DrawString(_font, label, new Vector2(barX, y), new Color(150, 150, 150), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);

            // Draw bar background (dark)
            int barY = y + 14;
            _spriteBatch.Draw(_pixel, new Rectangle(barX, barY, barWidth, BarHeight), new Color(20, 20, 30));

            // Draw bar fill
            float fillPercent = Math.Clamp(currentValue / maxValue, 0f, 1f);
            int fillWidth = (int)(barWidth * fillPercent);
            if (fillWidth > 0)
            {
                _spriteBatch.Draw(_pixel, new Rectangle(barX, barY, fillWidth, BarHeight), barColor);
            }

            // Draw bar border
            _spriteBatch.Draw(_pixel, new Rectangle(barX, barY, barWidth, 1), border);
            _spriteBatch.Draw(_pixel, new Rectangle(barX, barY + BarHeight - 1, barWidth, 1), border);
            _spriteBatch.Draw(_pixel, new Rectangle(barX, barY, 1, BarHeight), border);
            _spriteBatch.Draw(_pixel, new Rectangle(barX + barWidth - 1, barY, 1, BarHeight), border);

            // The current percentage, centered on the bar (with a shadow so it reads over the fill)
            string percentText = $"{(int)MathF.Round(fillPercent * 100f)}%";
            Vector2 textSize = _font.MeasureString(percentText) * FontScale;
            Vector2 textPos = new Vector2(barX + (barWidth - textSize.X) * 0.5f, barY + (BarHeight - textSize.Y) * 0.5f);
            _spriteBatch.DrawString(_font, percentText, textPos + Vector2.One, Color.Black, 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
            _spriteBatch.DrawString(_font, percentText, textPos, Color.White, 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
        }

        // -- Player Status Bars -----------------------------------------------
        // Shields (placeholder: 75%)
        DrawBar("SHIELDS", universe.Player.CurrentShieldPercentage, 100f, new Color(100, 150, 255), currentY);
        currentY += 14 + BarHeight + BarSpacing;

        // Hull/HP (placeholder: 100%)
        DrawBar("HULL", universe.Player.CurrentHullPercentage, 100f, new Color(100, 255, 100), currentY);
        currentY += 14 + BarHeight + BarSpacing;

        // Fuel (placeholder: 60%)
        DrawBar("FUEL", universe.Player.CurrentFuelPercentage, 100f, new Color(255, 200, 50), currentY);
        currentY += 14 + BarHeight + SectionSpacing;

        // -- Section Divider --------------------------------------------------
        DrawDivider(currentY);
        currentY += SectionSpacing;

        // -- Target Display (no label) ------------------------------------------
        // A planet targeted for docking takes this place and shows its name (in the colour of its minimap halo);
        // otherwise it shows the jump target.
        if (universe.Player.DockTarget is { } dockTarget)
        {
            string planetName = dockTarget.Name;
            Vector2 nameSize = _font.MeasureString(planetName) * FontScale;
            Vector2 namePos = new Vector2(
                mapLeft + (MapSize - nameSize.X) * 0.5f,
                currentY);
            _spriteBatch.DrawString(_font, planetName, namePos, new Color(80, 255, 220), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
            currentY += (int)nameSize.Y + SectionSpacing;
        }
        else if (universe.JumpRoute.Count > 0)
        {
            string targetSystemId = universe.JumpRoute[0];
            var targetNode = universe.Galaxy.FindById(targetSystemId);

            if (targetNode != null)
            {
                string displayName = targetNode.DisplayName;

                // Set text color based on gravity well status
                Color textColor = universe.Player.CanInitiateJump()
                    ? new Color(220, 220, 220)  // Bright when jump available
                    : new Color(80, 80, 80);    // Grey when a jump cannot start now

                // Draw system name centered
                Vector2 nameSize = _font.MeasureString(displayName) * FontScale;
                Vector2 namePos = new Vector2(
                    mapLeft + (MapSize - nameSize.X) * 0.5f,
                    currentY);
                _spriteBatch.DrawString(_font, displayName, namePos, textColor, 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
                currentY += (int)nameSize.Y + SectionSpacing;
            }
        }
        else
        {
            // No jump target set
            string noTarget = "Nav System Off";
            Vector2 textSize = _font.MeasureString(noTarget) * FontScale;
            Vector2 textPos = new Vector2(
                mapLeft + (MapSize - textSize.X) * 0.5f,
                currentY);
            _spriteBatch.DrawString(_font, noTarget, textPos, new Color(100, 100, 100), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
            currentY += (int)textSize.Y + SectionSpacing;
        }

        // -- Section Divider --------------------------------------------------
        DrawDivider(currentY);
        currentY += SectionSpacing;

        // -- Secondary Weapon Display (no label) ------------------------------
        string weaponText = "No Secondary Weapon";
        Vector2 weaponSize = _font.MeasureString(weaponText) * FontScale;
        _spriteBatch.DrawString(_font, weaponText, 
            new Vector2(mapLeft + ContentMargin, currentY), 
            new Color(100, 100, 100), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
        currentY += (int)weaponSize.Y + SectionSpacing;

        // -- Section Divider --------------------------------------------------
        DrawDivider(currentY);
        currentY += SectionSpacing;

        // -- Selection Display (no label) -------------------------------------
        const int SelectionSectionHeight = 104;

        if (universe.Player.Target != null && universe.Player.IsTargetValid(universe.Player.Target))
        {
            var target = universe.Player.Target;

            // Splash art -- the full width of the panel, its edges already faded into the background
            if (_assets.TryGet(target.SplashArtKey, out var splashTex) && splashTex != null)
            {
                int splashHeight = Math.Min(SelectionSectionHeight, MapSize * splashTex.Height / splashTex.Width);
                var splashBox = new Rectangle(mapLeft, currentY + (SelectionSectionHeight - splashHeight) / 2, MapSize, splashHeight);
                _spriteBatch.Draw(splashTex, splashBox, null, Color.White * 0.9f, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
            }

            // Name -- centered horizontally, flush to top of section, drawn over splash
            string nameText = target.Name ?? "Unknown";
            Vector2 nameSize = _font.MeasureString(nameText) * FontScale;
            float nameX = mapLeft + (MapSize - nameSize.X) / 2f;
            _spriteBatch.DrawString(_font, nameText,
                new Vector2(nameX, currentY + 1),
                new Color(220, 220, 220), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);

            // The faction the ship serves, under its name in the faction's colour
            if (target is Nonplayer { FactionId: not null } npcTarget && universe.FactionRegistry.Find(npcTarget.FactionId) is { } serves)
            {
                Vector2 factionSize = _font.MeasureString(serves.Name) * FontScale;
                _spriteBatch.DrawString(_font, serves.Name,
                    new Vector2(mapLeft + (MapSize - factionSize.X) / 2f, currentY + 1 + nameSize.Y),
                    new Color(serves.MapColor.R, serves.MapColor.G, serves.MapColor.B), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
            }

            // Hull -- bottom left, flush to bottom of section, drawn over splash
            string hullText = $"Hull: {target.CurrentHullPercentage:F0}%";
            Vector2 hullSize = _font.MeasureString(hullText) * FontScale;
            float hullY = currentY + SelectionSectionHeight - hullSize.Y - 1;
            _spriteBatch.DrawString(_font, hullText,
                new Vector2(mapLeft + ContentMargin, hullY),
                new Color(100, 220, 100), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
        }
        else
        {
            // Nothing selected -- vertically center the label in the fixed-height section
            string selectionText = "Nothing Selected";
            Vector2 selectionSize = _font.MeasureString(selectionText) * FontScale;
            float labelY = currentY + (SelectionSectionHeight - selectionSize.Y) / 2f;
            _spriteBatch.DrawString(_font, selectionText,
                new Vector2(mapLeft + ContentMargin, labelY),
                new Color(100, 100, 100), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
        }

        currentY += SelectionSectionHeight + SectionSpacing;

        // -- Section Divider --------------------------------------------------
        DrawDivider(currentY);
        currentY += SectionSpacing;

        // -- Player Stats Display (no label) ----------------------------------
        string[] stats = new[]
        {
            $"Credits: {universe.Player.Credits}",
            "Speed: 450 m/s",
            "Mass: 12.5 t",
            "Thrust: 260 N"
        };

        foreach (string stat in stats)
        {
            _spriteBatch.DrawString(_font, stat, 
                new Vector2(mapLeft + ContentMargin, currentY), 
                new Color(180, 180, 180), 0f, Vector2.Zero, FontScale, SpriteEffects.None, 0f);
            Vector2 statSize = _font.MeasureString(stat) * FontScale;
            currentY += (int)statSize.Y + 4;
        }
    }
}
