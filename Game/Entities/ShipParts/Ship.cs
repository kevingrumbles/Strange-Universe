using Microsoft.Xna.Framework;
using Strange_Universe.Game.NavSystem;
using Strange_Universe.Game.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Components.ShipComponents;

namespace Strange_Universe.Game.Entities.ShipParts;

/// <summary>
/// Base class for all ships (player and NPCs). A facade over small components:
/// <see cref="ShipPhysics"/>, <see cref="ShipDurability"/>, 
/// <see cref="WeaponSystem"/> and <see cref="ShipNavigator"/>.
/// It is a <see cref="WorldBody"/>: position, rotation, scale and velocity are the ship's own.
/// </summary>
public abstract class Ship : WorldBody
{
    /// <summary>
    /// This ship's type. Only its name is saved (see <see cref="ShipStatsConverter"/>). Set it with <see cref="AssignShipType"/>,
    /// which also gives the ship the type's default loadout.
    /// </summary>
    [JsonConverter(typeof(ShipStatsConverter))]
    public ShipStats ShipType { get; set; }

    /// <summary>
    /// Makes this ship a ship of <paramref name="shipType"/>: it takes the type's default loadout as its equipment (replacing
    /// what it had) and starts full of hull, shield and fuel. The loadout can be changed from there. The ship type object
    /// should not be given to another ship (make a new one, such as <c>new Shuttle()</c>, for each ship).
    /// </summary>
    public void AssignShipType(ShipStats shipType)
    {
        ShipType = shipType ?? throw new ArgumentNullException(nameof(shipType));
        Mass = shipType.Flight.Mass;

        Equipment = new List<EquipmentComponent>(shipType.DefaultLoadout);

        // Filled last: the maximums include what the equipment adds.
        CurrentHullStrength = MaxHullStrength;
        CurrentShieldStrength = MaxShieldStrength;
        CurrentFuelLevel = MaxFuelLevel;
    }

    public string Name { get; set; }

    /// <summary>
    /// The money this ship carries. The player spends it at spaceports; an NPC has some from the moment it is made, for the player to loot later.
    /// Saved with the player (a save from before credits existed reads as 0).
    /// </summary>
    public int Credits { get; set; }

    public bool CanAfford(int amount) => amount >= 0 && Credits >= amount;

    /// <summary>Adds <paramref name="amount"/> to the ship's credits.</summary>
    public void Earn(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        Credits += amount;
    }
    public int? CurrentHullStrength   { get => Durability.Hull;   set => Durability.Hull = value; }
    public int? CurrentShieldStrength { get => Durability.Shield; set => Durability.Shield = value; }
    public int? CurrentFuelLevel      { get => Durability.Fuel;   set => Durability.Fuel = value; }
    [JsonConverter(typeof(EquipmentListConverter))]
    public List<EquipmentComponent> Equipment { get; set; } = new();

    // -- Equipment limits and value ------------------------------------------

    /// <summary>The total mass of the equipment the ship carries.</summary>
    [JsonIgnore] public float EquipmentMass => Equipment.Sum(item => item.Mass);

    /// <summary>What the equipment the ship carries is worth (the sum of the item prices).</summary>
    [JsonIgnore] public int EquipmentValue => Equipment.Sum(item => item.Price);

    /// <summary>What the ship is worth, for a trade-in: the ship itself plus everything it carries.</summary>
    [JsonIgnore] public int ShipValue => ShipType.Price + EquipmentValue;

    /// <summary>How many items of the same kind as <paramref name="item"/> (the same class: every weapon is one kind) the ship carries.</summary>
    public int CountLike(EquipmentComponent item) => Equipment.Count(other => other.GetType() == item.GetType());

    /// <summary>
    /// Whether <paramref name="item"/> can be installed: there must be a free slot of its kind, meaning fewer of that class than its
    /// <see cref="EquipmentComponent.SlotLimit"/> (<see cref="InstallCheck.NoSlot"/> otherwise, always for an unknown item), and its mass must fit in what the ship can still carry (<see cref="InstallCheck.TooHeavy"/>). The slot is checked first.
    /// </summary>
    public InstallCheck CheckInstall(EquipmentComponent item)
    {
        if (CountLike(item) >= item.SlotLimit(ShipType.Limits))
            return InstallCheck.NoSlot;
        if (EquipmentMass + item.Mass > ShipType.Limits.MaxMass)
            return InstallCheck.TooHeavy;
        return InstallCheck.Ok;
    }

    /// <summary>Adds <paramref name="item"/> to the ship's equipment if it fits (see <see cref="CheckInstall"/>); returns what the check said.</summary>
    public InstallCheck Install(EquipmentComponent item)
    {
        var check = CheckInstall(item);
        if (check == InstallCheck.Ok)
            Equipment.Add(item);
        return check;
    }

    /// <summary>Takes <paramref name="item"/> off the ship. Returns false when the ship does not carry it.</summary>
    public bool Uninstall(EquipmentComponent item) => Equipment.Remove(item);
    [JsonIgnore] public string Id { get; set; }
    [JsonIgnore] public Ship Target { get; set; }
    [JsonIgnore] public Vector2 CurrentGravity => StarSystem == null ? Vector2.Zero : StarSystem.Spatial.CalculateGravityAtLocation(Position);
    [JsonIgnore] public float Radius => ShipType.Flight.Radius;
    [JsonIgnore] public StarSystem StarSystem { get; set; }

    // -- Components ---------------------------------------------------------
    [JsonIgnore] public ShipPhysics    Physics    { get; }
    [JsonIgnore] public ShipDurability Durability { get; }
    [JsonIgnore] public WeaponSystem   Weapons    { get; }
    [JsonIgnore] public ShipNavigator  Navigator  { get; }

    [JsonIgnore] public float Speed => Velocity.Length();
    [JsonIgnore] public float MaxSpeed => ShipType.Flight.MaxSpeed;
    [JsonIgnore] public int MaxHullStrength => Durability.MaxHull;
    [JsonIgnore] public int MaxShieldStrength => Durability.MaxShield;
    [JsonIgnore] public int MaxFuelLevel => Durability.MaxFuel;
    [JsonIgnore] public float CurrentHullPercentage => Durability.HullPercentage;
    [JsonIgnore] public float CurrentShieldPercentage => Durability.ShieldPercentage;
    [JsonIgnore] public float CurrentFuelPercentage => Durability.FuelPercentage;
    [JsonIgnore] public float MaxAcceleration => Mass > 0f ? ShipType.Flight.ThrustForce / Mass : 0f;
    [JsonIgnore] public float DistanceFromSystemCenter => DistanceTo(Vector2.Zero);

    protected Ship(string name, ShipStats shipType) : this()
    {
        Name = name;
        AssignShipType(shipType);
    }

    /// <summary>
    /// Parameterless constructor used by System.Text.Json. Runtime components are
    /// created here because they are not persisted.
    /// </summary>
    protected Ship()
    {
        Physics    = new ShipPhysics(this, () => ShipType.Flight);
        Durability = new ShipDurability(() => ShipType.Durability, () => Equipment);
        Weapons    = new WeaponSystem(() => Equipment);
        Navigator  = new ShipNavigator(this);
    }

    /// <summary>
    /// Recomputes runtime-only physics state after construction or deserialization.
    /// Art is loaded on the render side (<c>AssetService.EnsureShipArt</c>) using
    /// <see cref="ShipAppearance.SpriteName"/>, <see cref="ShipAppearance.SplashName"/> and <see cref="SplashArtKey"/>.
    /// </summary>
    public virtual void Generate()
    {
        // Mass depends on ShipType, which is not available to the JSON constructor,
        // so it is (re)computed once everything is populated.
        Mass = ShipType.Flight.Mass;
    }

    /// <summary>Cache key used to look up this ship's splash/portrait art.</summary>
    [JsonIgnore] public string SplashArtKey => SplashArtKeyFor(ShipType);

    public static string SplashArtKeyFor(ShipStats shipType) => $"splash_{shipType.ShipTypeName}";

    // -- Movement -----------------------------------------------------------
    /// <inheritdoc cref="ShipPhysics.ApplyThrust"/>
    public void ApplyThrust(float deltaTime) => Physics.ApplyThrust(deltaTime);

    /// <inheritdoc cref="ShipPhysics.RotateTowards"/>
    public bool RotateTowards(float targetAngle, float deltaTime, float threshold = float.MaxValue)
        => Physics.RotateTowards(targetAngle, deltaTime, threshold);

    /// <inheritdoc cref="ShipPhysics.ApplyRotation"/>
    public void ApplyRotation(Direction d, float deltaTime) => Physics.ApplyRotation(d, deltaTime);

    /// <summary>
    /// Runs navigation, applies gravity and integrates physics, then advances weapon cooldowns.
    /// Should be called after all control inputs are applied.
    /// </summary>
    public void Update(float deltaTime)
    {
        if (Target != null && !IsTargetValid(Target))
            ClearTarget();

        // Nav tasks all need a system; a detached ship keeps its queue until it is attached.
        if (StarSystem != null)
            Navigator.Update(deltaTime);

        // Detached ships (no system yet) feel no gravity.
        Vector2 gravity = StarSystem?.Spatial.CalculateGravityAtLocation(Position) ?? Vector2.Zero;

        // Gravity is not capped by MaxSpeed - it can push ships beyond their normal limits
        Physics.Integrate(gravity, deltaTime, overspeedDrag: Navigator.ActiveTask is not { AllowsOverspeed: true });

        Weapons.UpdateCooldowns(deltaTime);
        Durability.Update(deltaTime);

        // The engines build up and die away over a fraction of a second, so the flame swells and fades instead of blinking.
        float target = Physics.ThrustedThisFrame ? 1f : 0f;
        Physics.ThrustedThisFrame = false;
        ThrustLevel = MoveToward(ThrustLevel, target, deltaTime * (target > ThrustLevel ? 8f : 5f));
    }

    /// <summary>How hard the engines are firing, 0 to 1, for drawing the flames. Not saved.</summary>
    [JsonIgnore] public float ThrustLevel { get; private set; }

    private static float MoveToward(float value, float target, float maxStep) =>
        value < target ? MathF.Min(value + maxStep, target) : MathF.Max(value - maxStep, target);

    // -- Navigation ---------------------------------------------------------
    [JsonIgnore] public bool HasActiveNavTask => Navigator.HasActiveTask;

    public void EnqueueNavTask(NavTask task) => Navigator.Enqueue(task);

    // -- Weapons ------------------------------------------------------------
    /// <summary>Fires all ready primary weapons into the current system's projectile list.</summary>
    public void FireWeapons()
    {
        if (StarSystem == null)
            return;
        Weapons.Fire(this, StarSystem.Projectiles);
    }

    // -- Hostility ----------------------------------------------------------
    private readonly HashSet<Ship> _hostiles = new();

    /// <summary>Ships this ship treats as enemies (for example, ones that shot it). Not saved.</summary>
    [JsonIgnore] public IReadOnlyCollection<Ship> Hostiles => _hostiles;

    /// <summary>Whether either ship has flagged the other as hostile: if one treats the other as a foe, so is it to that one.</summary>
    public bool IsHostileTo(Ship other) => other != null && (_hostiles.Contains(other) || other._hostiles.Contains(this));

    /// <summary>The ids of the factions this ship belongs to: one for an NPC of a faction, any number for the player's ship, none for a ship of no faction.</summary>
    [JsonIgnore] public virtual IEnumerable<string> Affiliations => Array.Empty<string>();

    /// <summary>
    /// Whether a faction this ship belongs to and one <paramref name="other"/> belongs to are hostile to each other (see <see cref="Faction.HostileFactionIds"/>). An NPC treats such a ship exactly as one that shot it
    /// (see <see cref="Nonplayer"/>).
    /// </summary>
    public virtual bool IsEnemyOf(Ship other)
    {
        var registry = StarSystem?.Universe?.FactionRegistry;
        return other != null && registry != null && Affiliations.Any(mine => other.Affiliations.Any(theirs => registry.IsHostile(mine, theirs)));
    }

    /// <summary>Whether this ship counts <paramref name="other"/> as a foe for either reason.</summary>
    public bool TreatsAsHostile(Ship other) => IsHostileTo(other) || IsEnemyOf(other);

    /// <summary>Flags <paramref name="other"/> as hostile. A ship is never hostile to itself.</summary>
    public void MarkHostile(Ship other)
    {
        if (other != null && !ReferenceEquals(other, this))
            _hostiles.Add(other);
    }

    public void ForgetHostile(Ship other) => _hostiles.Remove(other);

    /// <summary>Called after this ship has been damaged by <paramref name="attacker"/> and is still alive.</summary>
    protected virtual void OnAttacked(Ship attacker) { }

    /// <summary>Longest range of this ship's primary weapons; 0 when unarmed.</summary>
    [JsonIgnore] public float WeaponRange => Weapons.MaxRange;

    /// <summary>Muzzle speed of this ship's longest-range weapon, relative to the ship; 0 when unarmed.</summary>
    [JsonIgnore] public float ProjectileSpeed => Weapons.ProjectileSpeed;

    // -- Damage -------------------------------------------------------------
    /// <summary>
    /// Applies an incoming projectile, depleting shields first and then hull, and
    /// notifies the system so the renderer can show the hit.
    /// </summary>
    public void ApplyDamage(Projectile projectile)
    {
        if (projectile == null || IsDestroyed)
            return;

        // Captured before damage lands so the effect reflects the shield state that took the hit.
        bool shieldWasUp = CurrentShieldStrength is > 0;

        Durability.ApplyDamage(projectile.Damage, projectile.Owner);
        StarSystem?.Universe?.Events.Publish(new ShipDamaged(this, projectile, shieldWasUp));
        if (IsDestroyed)
            StarSystem?.Universe?.Events.Publish(new ShipDestroyed(this, projectile.Owner));
        else
            OnAttacked(projectile.Owner);
    }

    /// <inheritdoc cref="ShipDurability.ApplyDamage"/>
    public void ApplyDamage(int damage, Ship source = null) => Durability.ApplyDamage(damage, source);

    /// <summary>Recharges every shield generator to full at once.</summary>
    public void RefillShield() => Durability.Shield = Durability.MaxShield;

    [JsonIgnore] public bool IsDestroyed => Durability.IsDestroyed;

    [JsonIgnore] public Ship LastDamageSource => Durability.LastDamageSource;

    // -- Targeting ----------------------------------------------------------

    public float DistanceTo(Vector2 position) => Vector2.Distance(Position, position);

    /// <summary>Sets the current target. Does not allow targeting self.</summary>
    public void SetTarget(Ship target)
    {
        if (target != this)
            Target = target;
    }

    public void ClearTarget() => Target = null;

    /// <summary>True if the target is not null, not self, and still present in the system.</summary>
    public bool IsTargetValid(Ship target) =>
        target != null && target != this && StarSystem != null && StarSystem.AllShips().Contains(target);

    /// <summary>The nearest ship in the current system, excluding self.</summary>
    public Ship GetNearestTarget()
    {
        if (StarSystem == null)
            return null;

        Ship nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (var ship in StarSystem.AllShips())
        {
            if (ship == this) continue;

            float distance = DistanceTo(ship.Position);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = ship;
            }
        }
        return nearest;
    }

    /// <summary>
    /// True if the current velocity is heading toward <paramref name="position"/> and
    /// will be within <paramref name="dangerRadius"/> after <paramref name="lookAheadTime"/>.
    /// </summary>
    public bool IsApproachingCollision(Vector2 position, float dangerRadius, float lookAheadTime = 5f)
    {
        float distance = DistanceTo(position);

        if (distance > dangerRadius * 2f)
            return false;

        Vector2 toPosition = position - Position;
        if (toPosition.LengthSquared() < 0.1f)
            return true;

        float velocityTowardPosition = Vector2.Dot(Velocity, Vector2.Normalize(toPosition));
        if (velocityTowardPosition <= 0)
            return false;

        return distance - velocityTowardPosition * lookAheadTime <= dangerRadius;
    }

    /// <summary>True when the ship is where a jump can start: outside the asteroid belt and clear of every gravity well.</summary>
    public bool CanJump() => !IsInsideAsteroidBelt() && !IsInsideGravityWell();

    /// <summary>True when the ship is inside the gravity well of a star or planet. Checked by position, so it holds even while gravity's pull is switched off.</summary>
    public bool IsInsideGravityWell() => StarSystem?.Spatial.IsInsideGravityWell(Position) ?? false;

    /// <summary>True when the ship is between the inner and outer edge of the system's asteroid belt (a system with no asteroids has no belt).</summary>
    public bool IsInsideAsteroidBelt() =>
        StarSystem is { AsteroidCount: > 0 } system
        && DistanceFromSystemCenter <= system.AsteroidBeltOuterRadius;
}
