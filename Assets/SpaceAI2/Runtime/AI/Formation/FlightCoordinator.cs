using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    /// <summary>Assigns free allies to small flights. The world owns the pool and the scan budget.</summary>
    internal sealed class FlightCoordinator
    {
        private const float ScanPeriod = 0.75f;
        private const int ScanBudget = 4;
        private const float LeaveDelay = 6f;
        private readonly List<Formation> flights = new List<Formation>();
        private readonly Stack<Formation> pool = new Stack<Formation>();
        private readonly List<SpaceShip> nearby = new List<SpaceShip>();
        private readonly HashSet<CombatBrain> reserved = new HashSet<CombatBrain>();
        private float credit;
        private int cursor;

        public int Count => flights.Count;

        public void WarmUp(SpaceAIWorld world)
        {
            int count = CombatBrain.Active.Count;
            nearby.Capacity = Mathf.Max(nearby.Capacity, world.Registry.All.Count);
            // Pairs are the worst case for the number of active flights.
            int expected = count / 2;
            if (flights.Capacity < expected) flights.Capacity = expected;
            while (pool.Count + flights.Count < expected) pool.Push(Create(world));
        }

        private static Formation Create(SpaceAIWorld world)
        {
            var obj = new GameObject("AI Flight");
            obj.SetActive(false);
            obj.transform.SetParent(world.transform, false);
            var flight = obj.AddComponent<Formation>();
            flight.Reserve(world.FlightSize - 1);
            return flight;
        }

        public void Tick(SpaceAIWorld world, List<Formation> formations, float dt)
        {
            if (!world.AutomaticFormations || world.FlightProfile == null)
            {
                Clear();
                return;
            }

            reserved.Clear();
            // Claim explicit rosters before the first tick of a newly enabled manual flight.
            foreach (Formation flight in formations)
            {
                if (flight.IsAutomatic || flight.Profile == null) continue;
                if (flight.Leader != null && CombatBrain.TryFind(flight.Leader, out var lead)) reserved.Add(lead);
                foreach (CombatBrain wing in flight.Roster)
                    if (wing != null) reserved.Add(wing);
            }

            for (int i = flights.Count - 1; i >= 0; i--)
                if (!Maintain(flights[i], world, dt)) Recycle(i);

            var pilots = CombatBrain.Active;
            if (dt <= 0f || pilots.Count < 2) return;
            credit = Mathf.Min(ScanBudget, credit + pilots.Count * dt / ScanPeriod);
            int checks = Mathf.Min((int)credit, pilots.Count);
            credit -= checks;
            for (int i = 0; i < checks; i++)
            {
                if (cursor >= pilots.Count) cursor = 0;
                CombatBrain pilot = pilots[cursor++];
                if (pilot.AutomaticFlight == null && Available(pilot)) Recruit(world, pilot);
            }
        }

        private bool Available(CombatBrain pilot) => pilot != null && pilot.CanFormUp &&
            (reserved.Count == 0 || !reserved.Contains(pilot));

        // Escort chains share the protected ship. A loop or a missing charge is not a free patrol.
        private static CombatBrain Charge(CombatBrain pilot)
        {
            for (int depth = 0; depth < 8; depth++)
            {
                if (pilot.Order != ShipOrder.Escort) return pilot;
                if (pilot.EscortTarget == null || !CombatBrain.TryFind(pilot.EscortTarget, out pilot)) return null;
            }
            return null;
        }

        private static bool Leads(CombatBrain a, CombatBrain b)
        {
            if (a.Order != ShipOrder.Patrol) return b.Order == ShipOrder.Patrol;
            if (b.Order != ShipOrder.Patrol) return false;
            ShipProfile first = a.Ship.Motor.Profile, second = b.Ship.Motor.Profile;
            if (first.CruiseSpeed != second.CruiseSpeed) return first.CruiseSpeed < second.CruiseSpeed;
            if (first.Radius != second.Radius) return first.Radius > second.Radius;
            return Skill(a) > Skill(b);
        }

        private static float Skill(CombatBrain pilot) =>
            pilot.Context.Pilot.Profile != null ? pilot.Context.Pilot.Profile.Teamwork : 0f;

        private static bool Compatible(CombatBrain lead, CombatBrain wing)
        {
            if (!lead.Ship.IsAlly(wing.Ship)) return false;
            Formation flight = lead.AutomaticFlight;
            if (flight == null) return true;
            // Friendship is not transitive across trade partners.
            foreach (var other in flight.Roster)
                if (other != wing && !other.Ship.IsAlly(wing.Ship)) return false;
            return true;
        }

        private void Recruit(SpaceAIWorld world, CombatBrain pilot)
        {
            float radius = world.JoinRadius;
            Vector3 position = pilot.Ship.Snapshot.Position;
            if (pilot.Order == ShipOrder.Escort)
            {
                var charge = Charge(pilot);
                if (!Available(charge) || (charge.Ship.Snapshot.Position - position).sqrMagnitude > radius * radius ||
                    !Compatible(charge, pilot)) return;
                Formation existing = charge.AutomaticFlight;
                if (existing != null && existing.FlightLead != charge) return;
                // A late escort has priority over volunteers but cannot displace another escort.
                if (!HasRoom(charge, world.FlightSize))
                {
                    int slot = existing.Roster.Count - 1;
                    while (slot >= 0 && existing.Roster[slot].Order != ShipOrder.Patrol) slot--;
                    if (slot < 0) return;
                    Release(existing.Roster[slot]);
                    existing.Roster.RemoveAt(slot);
                }
                Join(world, charge, pilot);
                return;
            }

            world.Registry.Query(position, radius, nearby);
            float best = float.PositiveInfinity;
            CombatBrain leader = null, member = null;
            foreach (SpaceShip ship in nearby)
            {
                if (ReferenceEquals(ship, pilot.Ship) || !CombatBrain.TryFind(ship, out var other) ||
                    other.Order == ShipOrder.Escort || !HasRoom(other, world.FlightSize) || !Available(other)) continue;
                bool join = other.AutomaticFlight != null || Leads(other, pilot);
                CombatBrain a = join ? other : pilot;
                CombatBrain b = join ? pilot : other;
                if (b.Order != ShipOrder.Patrol || !Compatible(a, b)) continue;
                // Avoid making a slow ship chase a fighter that is already leading a flight.
                if (a.Order == ShipOrder.Patrol && a.Ship.Motor.Profile.CruiseSpeed > b.Ship.Motor.Profile.MaxSpeed) continue;
                float cost = (ship.Snapshot.Position - position).sqrMagnitude / (radius * radius);
                if (a.AutomaticFlight != null) cost -= 1f;
                if (a.Order != ShipOrder.Patrol) cost -= 2f;
                else if (a.Ship.Snapshot.Radius > b.Ship.Snapshot.Radius * 1.5f) cost -= 1f;
                cost -= Skill(a) * 0.1f;
                if (cost >= best) continue;
                best = cost;
                leader = a;
                member = b;
            }
            if (leader != null) Join(world, leader, member);
        }

        private static bool HasRoom(CombatBrain lead, int size)
        {
            Formation flight = lead.AutomaticFlight;
            return flight == null || (flight.FlightLead == lead && flight.Roster.Count < size - 1);
        }

        private void Join(SpaceAIWorld world, CombatBrain lead, CombatBrain member)
        {
            Formation flight = lead.AutomaticFlight;
            if (flight == null)
            {
                flight = pool.Count != 0 ? pool.Pop() : Create(world);
                flight.BeginFlight(world.FlightProfile, lead, world.FlightSize - 1);
                lead.AutomaticFlight = flight;
                flights.Add(flight);
                flight.gameObject.SetActive(true);
            }
            flight.Roster.Add(member);
            member.AutomaticFlight = flight;
            member.SeparatedTime = 0f;
            UpdateShape(flight);
        }

        private static void UpdateShape(Formation flight)
        {
            flight.RosterChanged();
            CombatBrain lead = flight.FlightLead;
            foreach (var wing in flight.Roster)
                if (wing.Order == ShipOrder.Escort || lead.Order != ShipOrder.Patrol ||
                    lead.Ship.Snapshot.Radius > wing.Ship.Snapshot.Radius * 1.5f)
                {
                    flight.SetShape(FormationShape.Escort);
                    return;
                }
            flight.UseProfileShape();
        }

        private bool Maintain(Formation flight, SpaceAIWorld world, float dt)
        {
            if (!flight.isActiveAndEnabled) return false;
            flight.Profile = world.FlightProfile;
            CombatBrain lead = flight.FlightLead;
            List<CombatBrain> wings = flight.Roster;
            int previous = wings.Count;
            if (!Available(lead) || lead.Order == ShipOrder.Escort)
            {
                CombatBrain heir = null;
                foreach (var pilot in wings)
                    if (Available(pilot) && pilot.Order == ShipOrder.Patrol && (heir == null || Leads(pilot, heir)))
                        heir = pilot;
                if (heir == null) return false;
                Release(lead);
                wings.Remove(heir);
                flight.ChangeLead(heir);
                lead = heir;
            }

            float range = Mathf.Max(world.JoinRadius * 1.6f, flight.EffectiveSpacing * (wings.Count + 1));
            int kept = 0;
            for (int i = 0; i < wings.Count; i++)
            {
                CombatBrain pilot = wings[i];
                if (!Available(pilot) || kept >= world.FlightSize - 1 ||
                    (pilot.Order != ShipOrder.Patrol && Charge(pilot) != lead) ||
                    !StillAllied(lead.Ship, pilot.Ship, wings, kept))
                {
                    Release(pilot);
                    continue;
                }
                float distance = (pilot.Ship.Snapshot.Position - lead.Ship.Snapshot.Position).sqrMagnitude;
                pilot.SeparatedTime = distance > range * range ? pilot.SeparatedTime + dt : 0f;
                if (pilot.SeparatedTime >= LeaveDelay)
                {
                    Release(pilot);
                    continue;
                }
                if (kept != i) wings[kept] = pilot;
                kept++;
            }
            if (kept != wings.Count) wings.RemoveRange(kept, wings.Count - kept);
            if (wings.Count != previous) UpdateShape(flight);
            return wings.Count != 0;
        }

        private static bool StillAllied(SpaceShip lead, SpaceShip member, List<CombatBrain> wings, int count)
        {
            if (!lead.IsAlly(member)) return false;
            for (int i = 0; i < count; i++)
            {
                SpaceShip other = wings[i].Ship;
                if (ReferenceEquals(member.Faction, other.Faction) && member.Team == other.Team) continue;
                if (!member.IsAlly(other)) return false;
            }
            return true;
        }

        private static void Release(CombatBrain pilot)
        {
            if (pilot == null) return;
            if (pilot.Formation != null && pilot.Formation.IsAutomatic) Formation.Detach(pilot);
            pilot.AutomaticFlight = null;
            pilot.SeparatedTime = 0f;
        }

        private void Recycle(int index)
        {
            var flight = flights[index];
            Release(flight.FlightLead);
            foreach (var wing in flight.Roster) Release(wing);
            flight.EndFlight();
            flights.RemoveAt(index);
            pool.Push(flight);
        }

        public void Clear()
        {
            for (int i = flights.Count - 1; i >= 0; i--) Recycle(i);
            reserved.Clear();
            nearby.Clear();
            cursor = 0;
            credit = 0f;
        }
    }
}
