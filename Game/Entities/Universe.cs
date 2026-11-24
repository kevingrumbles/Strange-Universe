using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.EquipmentComponents;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.NavSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.EventSystem;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Strange_Universe.Game.Entities.ShipParts;

namespace Strange_Universe.Game.Entities;

/// <summary>
/// A generated universe. Owns all <see cref="StarSystem"/>s and drives the
/// update of whichever one is currently active.
/// Persisted to <c>universe-settings.json</c> with only identity fields.
/// </summary>
public class Universe : IDisposable
{
    public Guid   Id   { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New Universe";
    public Player Player { get; set; }
    public string Seed { get; set; }

    /// <summary>Runtime toggles supplied by the host; not persisted.</summary>
    [JsonIgnore] public GameSettings Settings { get; set; } = new();

    private StarSystem _activeStarSystem;

    /// <summary>The system the player is in. Set by <see cref="Generate"/> and <see cref="EnterSystem"/>; has no side effects.</summary>
    [JsonIgnore]
    public StarSystem ActiveStarSystem => _activeStarSystem
        ?? throw new InvalidOperationException("No star system has been entered. Call Generate(...) first.");

    /// <summary>
    /// Builds the system for <paramref name="node"/>, makes it active, attaches the player and records
    /// it as the player's current system. Does not wait for the system's nebula: it is generated in the background and shows once <see cref="Update"/> uploads it.
    /// </summary>
    public StarSystem EnterSystem(StarSystemNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        // Generation is pure; everything that touches shared state happens here, in this order.
        var system = StarSystem.Create(node, this, _assets);

        // Expand the galaxy around a node only the first time it is entered.
        if (!node.Discovered)
        {
            node.Discovered = true;
            int known = StarSystemNodes.Count;
            Galaxy.GenerateConnections(node, system.SystemConnectionCount, Seed);
            foreach (var created in StarSystemNodes.Skip(known).ToList())
                EventController.StarSystemSpawnEvent(created);
        }

        system.AttachAssets();

        _activeStarSystem = system;
        Player.StarSystem = _activeStarSystem;
        Player.CurrentStarSystemID = node.SystemId;
        Player.RefillShield(); // shields are always full when the player loads into a system
        Events.Publish(new SystemEntered(_activeStarSystem));
        return _activeStarSystem;
    }

    /// <summary>
    /// The node the player starts in: their saved system, else Sol, else the first node.
    /// Creates the default (Sol) node for a brand-new universe.
    /// </summary>
    private StarSystemNode ResolveStartNode()
    {
        if (StarSystemNodes.Count == 0)
            StarSystemNodes.Add(new StarSystemNode(Seed, position: Vector2.Zero, backConnection: null, existingNodes: StarSystemNodes));

        return Galaxy.FindById(Player.CurrentStarSystemID)
            ?? StarSystemNodes.FirstOrDefault(n => n.IsHome)
            ?? StarSystemNodes[0];
    }

    private List<StarSystemNode> _starSystemNodes = new();
    private GalaxyGraph _galaxy;

    public List<StarSystemNode> StarSystemNodes
    {
        get => _starSystemNodes;
        set { _starSystemNodes = value ?? new(); _galaxy = null; }
    }

    /// <summary>Indexed view over <see cref="StarSystemNodes"/> with connection generation.</summary>
    [JsonIgnore]
    public GalaxyGraph Galaxy => _galaxy ??= new GalaxyGraph(_starSystemNodes);

    private EventController _eventController;

    /// <summary>Runs the universe's events: ships spawning in a system, random events in it and the creation of star systems.</summary>
    [JsonIgnore] public EventController EventController => _eventController ??= new EventController(this);

    private List<Faction> _factions = new();
    private FactionRegistry _factionRegistry;

    /// <summary>The factions of the universe, saved with it.</summary>
    public List<Faction> Factions
    {
        get => _factions;
        set { _factions = value ?? new(); _factionRegistry = null; }
    }

    /// <summary>Who owns which system, over <see cref="Factions"/>.</summary>
    [JsonIgnore]
    public FactionRegistry FactionRegistry => _factionRegistry ??= new FactionRegistry(_factions);

    /// <summary>
    /// Every universe has the Imperium of Man, with Sol as its home. It is made here when there is none: for a new universe and for a save made before factions.
    /// </summary>
    private void EnsureImperium()
    {
        var sol = StarSystemNodes.FirstOrDefault(n => n.IsHome);
        if (Factions.Count == 0 && sol != null)
        {
            Factions.Add(Faction.Imperium(sol.SystemId));
            _factionRegistry = null;
        }
        FactionRegistry.RemoveUnknownSystems(Galaxy);
    }

    public const int NebulaPoolSize = 6;

    /// <summary>Texture id of nebula <paramref name="index"/> in the pool of the universe with <paramref name="seed"/>.</summary>
    public static string NebulaPoolId(string seed, int index) => $"{seed}_nebula_pool_{index}";

    // Runtime services; null until Generate(...) supplies them.
    private IAssetRequests _assets;

    /// <summary>Shows a short message on the HUD (the playing screen listens for <see cref="MessageRequested"/>).</summary>
    public void Post(string message, int durationSeconds = 3) => Events.Publish(new MessageRequested(message, durationSeconds));

    /// <summary>Simulation events (damage, destruction, hits, system entry, messages). Never null.</summary>
    [JsonIgnore]
    public IEventBus Events { get; } = new EventBus();

    // One background generation task per pool slot, started at most once per launch.
    // Results are uploaded on the main thread (UploadFinishedNebulae).
    private readonly Task<Nebula>[] _nebulaTasks = new Task<Nebula>[NebulaPoolSize];
    private readonly bool[] _nebulaUploaded = new bool[NebulaPoolSize];
    private volatile bool _disposed;

    /// <summary>Shared nebula textures generated once per universe launch. Each StarSystem samples a crop of one of these.</summary>
    [JsonIgnore]
    public List<Nebula> NebulaPool { get; } = new();

    /// <summary>
    /// The route the player has selected on the Galaxy Map as a sequence of jump destinations.
    /// Empty when no route is selected. After each jump, the first system is removed from the list.
    /// </summary>
    [JsonIgnore]
    public List<string> JumpRoute { get; set; } = new();

    /// <summary>
    /// The system the player has selected on the Galaxy Map as the next jump destination.
    /// Null when no destination is selected or after a successful jump.
    /// Convenience property that returns the first system in JumpRoute, or null if empty.
    /// </summary>
    [JsonIgnore]
    public string SelectedJumpTargetSystemId
    {
        get => JumpRoute.Count > 0 ? JumpRoute[0] : null;
        set
        {
            JumpRoute.Clear();
            if (value != null)
                JumpRoute.Add(value);
        }
    }

    /// <summary>The credits a new player starts with.</summary>
    public const int StartingCredits = 1000;

    public Universe() { }
    public Universe(string name, string seed = null) : this()
    {
        Guid id = Guid.NewGuid();
        if (string.IsNullOrWhiteSpace(name)) name = "New Universe";

        Id = id;
        Name = name;
        Seed = seed ?? id.ToString();
        Player = new Player(name, new Runner()) { Credits = StartingCredits };
    }

    public void Update(float deltaTime, InputState input)
    {
        UploadFinishedNebulae();

        if (!IsDocked) // nothing is simulated while docked: there is no active star system
            ActiveStarSystem.Update(deltaTime, input);

        // The nebulae use every core for seconds, so they start only once the game has run a frame, not while it is starting up.
        if (_nebulaStartIndex >= 0)
        {
            int first = _nebulaStartIndex;
            _nebulaStartIndex = -1;
            StartNebula(first).ContinueWith(_ => StartRemainingNebulae(), TaskScheduler.Default); // the rest wait so they don't compete with it for CPU
        }

        // Once the nebulae are done (or were never wanted) the art of the ships not met yet is made in the background, so buying one is instant.
        if (_shipPreloadPending && (!_nebulaWanted || _nebulaUploaded.All(uploaded => uploaded)))
        {
            _shipPreloadPending = false;
            _assets.PreloadShipArt(ShipStats.BuiltIn());
        }
    }

    // -- Docking -----------------------------------------------------------------

    /// <summary>The planet the player is docked at; null when flying. Runtime only: it is not saved, so a loaded game starts in the ship.</summary>
    [JsonIgnore] public Planet DockedAt { get; private set; }

    [JsonIgnore] public bool IsDocked => DockedAt != null;

    /// <summary>
    /// Docks the player at <paramref name="planet"/>, which must have a spaceport. The active star system is cleared (nothing in it survives; it is
    /// rebuilt on <see cref="Undock"/>), the player stops and keeps the position in the system they are saved with, and <see cref="PlayerDocked"/> is
    /// published (the playing screen saves on it). Does nothing when already docked.
    /// </summary>
    public void Dock(Planet planet)
    {
        ArgumentNullException.ThrowIfNull(planet);
        if (planet.Spaceport == null)
            throw new ArgumentException("That planet has no spaceport.", nameof(planet));
        if (IsDocked)
            return;

        Player.Navigator.Clear();
        Player.Velocity = Vector2.Zero;
        Player.ClearDockTarget();

        DockedAt = planet;
        _activeStarSystem = null;
        Player.StarSystem = null;

        Events.Publish(new PlayerDocked(planet));
    }

    /// <summary>
    /// Leaves the spaceport: the player's system is built again and they are put back where they docked, at rest, with full shields.
    /// Does nothing when not docked.
    /// </summary>
    public void Undock()
    {
        if (!IsDocked)
            return;

        var planet = DockedAt;
        Vector2 where = Player.Position;
        StarSystemNode node = ResolveStartNode();

        DockedAt = null;
        EnterSystem(node);
        Player.Position = where;
        Player.Velocity = Vector2.Zero;

        Events.Publish(new PlayerUndocked(planet));
    }

    /// <summary>
    /// Makes the selected galaxy-map route the player's target: when a route is selected, the spaceport targeted for landing is dropped, so the HUD shows the
    /// route. A targeted ship is not touched. Called when the map is opened and when it is closed. With no route selected, nothing changes.
    /// </summary>
    public void TargetJumpRoute()
    {
        if (JumpRoute.Count == 0)
            return;

        Player.ClearDockTarget();
    }

    // -- Trading ---------------------------------------------------------------------
    // Each returns true when it went through. A refusal changes nothing and says why with a message (<see cref="Post"/>), so whatever lists the stock
    // (the spaceport screen) only has to try the trade.

    /// <summary>
    /// Buys <paramref name="item"/> for the docked player: its price is spent and it is installed. <paramref name="item"/> must be a new object that no
    /// ship holds (the catalog builds a fresh one with every read of <see cref="EquipmentCatalog.All"/>). Credits are checked first, then whether it fits
    /// (<see cref="Ship.CheckInstall"/>).
    /// </summary>
    public bool BuyEquipment(EquipmentComponent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsDocked)
            return false;
        if (!Player.CanAfford(item.Price))
            return Refuse("Not enough credits");

        switch (Player.Install(item)) // adds it only if it fits
        {
            case InstallCheck.NoSlot: return Refuse($"No free slot for {item.EquipmentName}");
            case InstallCheck.TooHeavy: return Refuse($"{item.EquipmentName} is too heavy for this ship");
        }

        Player.Credits -= item.Price;
        Post($"Bought {item.EquipmentName}");
        return true;
    }

    /// <summary>
    /// Buys a ship of <paramref name="type"/> for the docked player. <paramref name="type"/> must be a new object (<see cref="ShipStats.BuiltIn"/> builds
    /// them). The ship costs its list price (the ship and the equipment it comes with) minus what the player's current ship is worth (the ship and
    /// everything it carries); when the new one is worth less the player is paid the difference. The new ship replaces the old one and comes equipped
    /// with its default loadout, full of hull, shield and fuel; the player's position, name and credits carry over.
    /// </summary>
    public bool BuyShip(ShipStats type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!IsDocked)
            return false;

        int cost = ShipCostAfterTradeIn(type);
        if (cost > 0 && !Player.CanAfford(cost))
            return Refuse("Not enough credits");

        Player.Credits -= cost; // a negative cost pays the player

        Player.AssignShipType(type);
        _assets?.EnsureShipArt(type);
        Post($"Bought a {type.ShipTypeName}");
        return true;
    }

    /// <summary>What buying a ship of <paramref name="type"/> would cost the player now, after the trade-in. Negative when they would be paid.</summary>
    public int ShipCostAfterTradeIn(ShipStats type) => type.ListPrice - Player.ShipValue;

    /// <summary>Sells <paramref name="item"/>, which the docked player carries, back for its price.</summary>
    public bool SellEquipment(EquipmentComponent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsDocked)
            return false;
        if (!Player.Uninstall(item))
            return Refuse("The ship does not carry that");

        Player.Earn(item.Price);
        Post($"Sold {item.EquipmentName}");
        return true;
    }

    private bool Refuse(string reason)
    {
        Post(reason);
        return false;
    }

    /// <summary>
    /// A hint for the HUD about the spaceport the player has targeted: "L: dock at X" when they can dock now, "Slow down to dock at X" when they are in
    /// range but too fast. Null when nothing is targeted, the target is out of range, or the player is docked.
    /// </summary>
    public string DockingHint()
    {
        if (IsDocked)
            return null;

        var target = Player.DockTarget;
        if (target == null)
            return null;

        return target.CheckDocking(Player) switch
        {
            DockingCheck.Ok => $"L: dock at {target.Name}",
            DockingCheck.TooFast => $"Slow down to dock at {target.Name}",
            _ => null,
        };
    }

    /// <summary>
    /// Starts a play session: attaches runtime services, starts nebula generation (the starting
    /// system's nebula first, unless <see cref="GameSettings.PauseNebulaGeneration"/>, and only once the game is running) and enters the player's starting system.
    /// </summary>
    public void Generate(IAssetRequests assets)
    {

        // A new asset owner (new session) or a disposed universe needs its nebulae uploaded again;
        // uploaded pixels were released, so they are regenerated.
        if (_disposed || !ReferenceEquals(assets, _assets))
            ResetNebulaState();
        _disposed = false;

        _assets = assets;

        StarSystemNode start = ResolveStartNode();
        EnsureImperium();
        _nebulaWanted = assets != null && !Settings.PauseNebulaGeneration;
        _nebulaStartIndex = _nebulaWanted ? StarSystemGenerator.NebulaIndexFor(start.SystemId, NebulaPoolSize) : -1;
        _shipPreloadPending = assets != null;
        Player.Generate();
        _assets?.EnsureShipArt(Player.ShipType);
        EnterSystem(start);

        // A player with no location has never been placed (a new universe, including one that was saved before it was first
        // played): it spawns now.
        if (Player.Location is null && !Player.Navigator.Has<SpawnTask>())
            Player.EnqueueNavTask(new SpawnTask(Player));
    }

    private bool _nebulaWanted;
    private bool _shipPreloadPending;
    private int _nebulaStartIndex = -1; // the slot to generate first at the end of the first update; -1 when there is nothing to start

    /// <summary>Starts every pool slot not already started. Each slot is generated at most once per session.</summary>
    private void StartRemainingNebulae()
    {
        if (_disposed) return;
        for (int i = 0; i < NebulaPoolSize; i++)
            StartNebula(i);
    }

    private void ResetNebulaState()
    {
        _nebulaStartIndex = -1;
        for (int i = 0; i < NebulaPoolSize; i++)
        {
            Volatile.Write(ref _nebulaTasks[i], null);
            _nebulaUploaded[i] = false;
        }
        NebulaPool.Clear();
    }

    /// <summary>
    /// Pixel data is computed on the thread pool only. Textures, the texture cache and
    /// <see cref="NebulaPool"/> are touched exclusively on the main thread, because MonoGame
    /// has no synchronization context. Thread-safe: slots may be started from a continuation.
    /// </summary>
    private Task<Nebula> StartNebula(int index)
    {
        string id = NebulaPoolId(Seed, index);
        var created = new Task<Nebula>(() => new Nebula(id));
        var existing = Interlocked.CompareExchange(ref _nebulaTasks[index], created, null);
        if (existing != null) return existing;
        created.Start(TaskScheduler.Default);
        return created;
    }

    /// <summary>Uploads nebulae whose background generation has finished. Main thread only.</summary>
    private void UploadFinishedNebulae()
    {
        for (int i = 0; i < NebulaPoolSize; i++)
            if (!_nebulaUploaded[i] && Volatile.Read(ref _nebulaTasks[i])?.IsCompletedSuccessfully == true)
                UploadNebula(i);
    }

    private void UploadNebula(int index)
    {
        if (_disposed) return;
        var nebula = _nebulaTasks[index].Result;
        _nebulaUploaded[index] = true;
        _assets.RegisterNebula(nebula);
        NebulaPool.Add(nebula);
    }

    public void Dispose()
    {
        _disposed = true;

        // Nebula textures are owned by the render-side texture cache; only drop data here.
        NebulaPool.Clear();
    }
}
