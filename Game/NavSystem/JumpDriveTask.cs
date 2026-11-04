using System;
using Strange_Universe.Game.Entities.ShipParts;

namespace Strange_Universe.Game.NavSystem
{
    /// <summary>
    /// Second stage of a jump, scripted rather than flown: the jump drive accelerates the ship along its facing,
    /// ignoring the normal speed limit, until it is beyond the system edge and at hyperspace speed. Completes there. A ship that is already beyond the edge
    /// keeps accelerating until it reaches that speed, so it never leaves without the speed-up.
    /// </summary>
    public class JumpDriveTask : NavTask
    {
        /// <summary>How fast the speed compounds each second at the end of the jump: the speed grows by this fraction of itself, scaled by how far along the jump the ship is.</summary>
        public const float CompoundRate = 2.5f;

        /// <summary>The jump is made at this multiple of the ship's normal top speed.</summary>
        public const float HyperspaceSpeedFactor = 50f;

        public JumpDriveTask(Ship owner) : base(owner)
        {
        }

        public override void Update(float deltaTime)
        {
            if (Owner == null) return;

            float distanceFromCenter = Owner.Position.Length();
            float systemRadius = World?.SystemRadius ?? 50000f;

            float hyperspaceSpeed = Owner.ShipType.Flight.MaxSpeed * HyperspaceSpeedFactor;
            if (distanceFromCenter > systemRadius && Owner.Velocity.LengthSquared() > hyperspaceSpeed * hyperspaceSpeed)
            {
                Complete();
                return;
            }

            // Starts at the engine's thrust, then the speed compounds: the farther along the jump the ship is, the more of its existing speed it gains each
            // second. Beyond the system edge the progress stays at 1, so a ship that starts out there still speeds up smoothly.
            float mandevilleRadius = World?.MandevilleRadius ?? 5000f;
            float progress = Math.Clamp((distanceFromCenter - mandevilleRadius) / (systemRadius - mandevilleRadius), 0f, 1f);
            float acceleration = Owner.ShipType.Flight.ThrustForce + Owner.Speed * CompoundRate * progress;

            // Accelerate along the facing the ship aligned to. (Following the current velocity instead would send a
            // ship with leftover drift off sideways or even backwards.) Velocity is changed directly to bypass the
            // MaxSpeed soft cap: the jump drive overrides normal thrust limits.
            Owner.Velocity += Owner.Forward * acceleration * deltaTime;
        }
    }
}
