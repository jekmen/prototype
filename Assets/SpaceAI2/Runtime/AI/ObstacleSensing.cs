using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace SpaceAI2
{
    public class ObstacleSensing : IDisposable
    {
        private const int ProbesPerShip = 2;
        private const int MaxHits = 4;
        internal const float SideProbeAngle = 30f;

        private readonly List<AIPilot> batch = new List<AIPilot>();
        private readonly List<ProbeSetup> setups = new List<ProbeSetup>();
        private readonly RaycastHit[] sideHits = new RaycastHit[MaxHits];
        private NativeArray<SpherecastCommand> commands;
        private NativeArray<RaycastHit> results;

        public int Interval { get; set; } = 3;
        public LayerMask Mask { get; set; } = Physics.DefaultRaycastLayers;

        public void Run(List<AIPilot> pilots, ShipRegistry registry, int frame)
        {
            batch.Clear();
            setups.Clear();
            int interval = Mathf.Max(1, Interval);
            for (int i = 0; i < pilots.Count; i++)
            {
                AIPilot pilot = pilots[i];
                if ((i + frame) % interval != 0 || !pilot.TryPrepareProbes(out ProbeSetup setup)) continue;
                batch.Add(pilot);
                setups.Add(setup);
            }
            if (batch.Count == 0) return;

            int count = batch.Count * ProbesPerShip;
            EnsureCapacity(count);
            var query = new QueryParameters(Mask, false, QueryTriggerInteraction.Ignore, false);
            for (int i = 0; i < setups.Count; i++)
            {
                ProbeSetup s = setups[i];
                int k = i * ProbesPerShip;
                commands[k] = new SpherecastCommand(s.Origin, s.Radius, s.Forward, query, s.Range);
                commands[k + 1] = new SpherecastCommand(s.Origin, s.TurnRadius, s.TurnDirection, query, s.TurnRange);
            }

            SpherecastCommand.ScheduleBatch(commands.GetSubArray(0, count), results.GetSubArray(0, count * MaxHits), 8, MaxHits).Complete();

            for (int i = 0; i < batch.Count; i++)
            {
                ProbeSetup s = setups[i];
                int k = i * ProbesPerShip;
                var reading = new ObstacleReading { Probe = s };
                reading.Blocked = Nearest(k, registry, s.Range, out reading.Distance, out reading.Normal);
                // A clear tangent doesn't guarantee the inside of a banking turn is clear.
                if (Nearest(k + 1, registry, Mathf.Min(s.TurnRange, reading.Distance), out float distance, out Vector3 normal))
                {
                    reading.Blocked = true;
                    reading.Distance = distance;
                    reading.Normal = normal;
                }
                if (reading.Blocked)
                {
                    // Only blocked paths need a choice of exit. Resolve them immediately
                    // without a second job fence or a frame of latency.
                    reading.FreeUp = SideDistance(s, s.Up, registry);
                    reading.FreeDown = SideDistance(s, -s.Up, registry);
                    reading.FreeLeft = SideDistance(s, -s.Right, registry);
                    reading.FreeRight = SideDistance(s, s.Right, registry);
                }
                else if (batch[i].TryReturnCourse(out Vector3 course, out float range))
                {
                    // Clearing the tangent does not mean the path back to the target is open.
                    reading.ReturnBlocked = FreeDistance(s, course, range, registry) < range;
                }
                batch[i].ReceiveReading(reading);
            }
        }

        public void Dispose()
        {
            if (commands.IsCreated) commands.Dispose();
            if (results.IsCreated) results.Dispose();
        }

        private float SideDistance(in ProbeSetup probe, Vector3 side, ShipRegistry registry)
        {
            const float angle = SideProbeAngle * Mathf.Deg2Rad;
            Vector3 direction = probe.Forward * Mathf.Cos(angle) + side * Mathf.Sin(angle);
            return FreeDistance(probe, direction, probe.Range, registry);
        }

        private float FreeDistance(in ProbeSetup probe, Vector3 direction, float range, ShipRegistry registry)
        {
            int count = Physics.SphereCastNonAlloc(probe.Origin, probe.Radius, direction, sideHits,
                range, Mask, QueryTriggerInteraction.Ignore);
            float free = range;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = sideHits[i];
                if (hit.distance < free && !registry.IsShipCollider(ShipRegistry.ColliderId(hit))) free = hit.distance;
            }
            return free;
        }

        private bool Nearest(int command, ShipRegistry registry, float range, out float distance, out Vector3 normal)
        {
            distance = range;
            normal = Vector3.zero;
            bool found = false;
            for (int j = 0; j < MaxHits; j++)
            {
                RaycastHit hit = results[command * MaxHits + j];
                int id = ShipRegistry.ColliderId(hit);
                if (id == 0) break;
                if (registry.IsShipCollider(id) || hit.distance >= distance) continue;
                distance = hit.distance;
                normal = hit.normal;
                found = true;
            }
            return found;
        }

        private void EnsureCapacity(int count)
        {
            if (commands.IsCreated && commands.Length >= count) return;
            Dispose();
            int capacity = Mathf.NextPowerOfTwo(count);
            commands = new NativeArray<SpherecastCommand>(capacity, Allocator.Persistent);
            results = new NativeArray<RaycastHit>(capacity * MaxHits, Allocator.Persistent);
        }
    }
}
