using UnityEngine;

namespace SpaceAI2
{
    /// <summary>
    /// Keeps a wingman's slot: flies the leader's velocity plus a correction proportional to the slot error,
    /// boosting to rejoin from far away. Threats still win through Defend; orders decide whether combat wins.
    /// </summary>
    public class FormationBehavior : CombatBehavior
    {
        private const float Gain = 0.85f;
        private bool boosting;

        public override string Name => "Formation";

        public override float Score(CombatContext c)
        {
            Formation formation = c.Brain.Formation;
            if (formation == null || formation.Leader == null || formation.Profile == null) return 0f;
            switch (formation.Order)
            {
                // Holding formation only allows targets that attack the squad, and those must be fought off.
                case SquadOrder.HoldFormation: return c.HasTarget ? 0.4f : 0.85f;
                case SquadOrder.Regroup:
                case SquadOrder.SplitPairs:
                case SquadOrder.Cover: return c.HasTarget ? 0.1f : 0.85f;
                default: return 0.05f;
            }
        }

        public override void Execute(CombatContext c, float dt)
        {
            Formation formation = c.Brain.Formation;
            if (formation == null || formation.Leader == null || formation.Profile == null)
            {
                c.Pilot.Direct(c.Ship.Forward);
                c.Pilot.FireTarget = null;
                Finished = true;
                return;
            }

            ShipProfile ship = c.Ship.Motor.Profile;
            formation.GetStation(c.Brain.Slot, out Vector3 station, out Vector3 course, out Vector3 leaderForward);
            Vector3 error = station - c.Ship.Snapshot.Position;
            Vector3 desired = course + Vector3.ClampMagnitude(error * Gain, ship.BoostSpeed);

            // Nearby, let a trailing slot catch up instead of turning back. A distant pilot returning
            // from a fight must be able to reverse course even if the leader is flying away from the slot.
            float along = Vector3.Dot(desired, leaderForward);
            float range = Mathf.Max(1f, formation.Profile.BreakDistance);
            if (along < ship.MinSpeed && course.sqrMagnitude > 1f)
            {
                float close = 1f - Mathf.InverseLerp(range, 2f * range, error.magnitude);
                desired += leaderForward * ((ship.MinSpeed - along) * close);
            }

            if (course.sqrMagnitude < 0.0001f && error.sqrMagnitude < 1f)
                desired = Vector3.zero;

            float speed = desired.magnitude;
            float boostDistance = boosting ? formation.Profile.JoinDistance * 2f : formation.Profile.BreakDistance;
            boosting = speed > ship.MaxSpeed && error.sqrMagnitude > boostDistance * boostDistance &&
                Vector3.Dot(c.Ship.Snapshot.Forward, desired) > 0.9f * speed;
            c.Pilot.Direct(speed < 0.01f ? leaderForward : desired, ship.ThrottleFor(speed), boosting);
            // A wingman can take the same shot without starting an independent chase.
            SpaceShip fire = c.Target;
            if (fire == null && c.Brain.Engagement == Engagement.Attack)
            {
                SpaceShip partner = formation.PairLeader(c.Brain.Slot);
                if (partner != null) fire = CombatBrain.VictimOf(partner);
            }
            c.Pilot.FireTarget = fire;
        }

        public override void Enter(CombatContext c)
        {
            Finished = false;
            boosting = false;
        }
    }
}
