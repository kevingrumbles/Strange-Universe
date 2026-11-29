using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities.ShipParts;
using System;

namespace Strange_Universe.Game.NavSystem
{
    /// <summary>
    /// Last stage of a jump, scripted rather than flown: put the ship at the edge of the system it is arriving in,
    /// moving inward at hyperspace speed and facing the way it travels. For the player it also switches the game to the target system.
    /// Completes at once. The ship keeps that speed and is slowed by the ordinary overspeed deceleration (see <see cref="ShipPhysics"/>),
    /// so nothing locks the controls while it sheds the speed.
    /// </summary>
    public class ArrivalTask : NavTask
    {
        /// <summary>Speed on arrival, as a multiple of the ship's normal maximum speed.</summary>
        public const float SpeedMultiplier = 25f;

        private readonly string _targetSystemId;
        private readonly Vector2? _originGalaxyPosition;

        public ArrivalTask(Ship owner, Vector2? originGalaxyPosition, string targetSystemId) : base(owner)
        {
            _originGalaxyPosition = originGalaxyPosition;
            _targetSystemId = targetSystemId;
        }

        public override void Update(float deltaTime)
        {
            if (Owner == null) return;

            if (Owner is Player)
            {
                // Builds the new system, attaches the player and updates CurrentStarSystemID.
                var universe = World.Universe;
                universe.EnterSystem(universe.Galaxy.FindById(_targetSystemId));
            }

            Owner.Position = World.Spatial.GetSystemEdgeEntryPosition(_originGalaxyPosition, RandomFor("arrival"));

            Vector2 inward = MathHelpers.SafeNormalize(-Owner.Position, -Vector2.UnitX);

            // Arrive at hyperspace speed, pointing inward, and face the way the ship is travelling right away;
            // otherwise it would keep its outbound heading from the jump and only turn gradually.
            Owner.Velocity = inward * (Owner.ShipType.Flight.MaxSpeed * SpeedMultiplier);
            Owner.Rotation = (float)Math.Atan2(inward.Y, inward.X);

            Complete();
        }
    }
}
