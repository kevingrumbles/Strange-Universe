using System;
using Strange_Universe.Game.Entities.ShipParts;

namespace Strange_Universe.Game.NavSystem
{
    /// <summary>
    /// Second stage of a jump, scripted rather than flown: the jump drive accelerates the ship along its facing,
    /// ignoring the normal speed limit, until it reaches hyperspace speed. Completes there, wherever the ship is.
    /// </summary>
    public class JumpDriveTask : NavTask
    {
        /// <summary>How fast the speed compounds: each second the ship gains this multiple of its current speed.</summary>
        public const float CompoundRate = 2.5f;

        /// <summary>The jump is made at this multiple of the ship's normal top speed.</summary>
        public const float HyperspaceSpeedFactor = 50f;

        public JumpDriveTask(Ship owner) : base(owner)
        {
        }

        public override void Update(float deltaTime)
        {
            if (Owner == null) return;

            float hyperspaceSpeed = Owner.ShipType.Flight.MaxSpeed * HyperspaceSpeedFactor;
            if (Owner.Velocity.LengthSquared() > hyperspaceSpeed * hyperspaceSpeed)
            {
                Complete();
                return;
            }

            // Starts at the engine's thrust, then the speed compounds on itself until the threshold is reached.
            float acceleration = Owner.ShipType.Flight.ThrustForce + Owner.Speed * CompoundRate;

            // Accelerate along the facing the ship aligned to. (Following the current velocity instead would send a
            // ship with leftover drift off sideways or even backwards.) Velocity is changed directly to bypass the
            // MaxSpeed soft cap: the jump drive overrides normal thrust limits.
            Owner.Velocity += Owner.Forward * acceleration * deltaTime;
        }
    }
}
