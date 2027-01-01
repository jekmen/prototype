using NUnit.Framework;
using UnityEngine;

namespace SpaceAI2.Tests
{
    public sealed class FormationTests
    {
        private GameObject root;
        private FormationProfile profile;
        private Formation flight;
        private CombatBrain lead;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Test flight");
            flight = root.AddComponent<Formation>();
            profile = ScriptableObject.CreateInstance<FormationProfile>();
            lead = Pilot("Leader");
        }

        private CombatBrain Pilot(string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(root.transform, false);
            return obj.AddComponent<CombatBrain>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void PresetsKeepStationsDistinctAndDoNotMoveTheLeader()
        {
            profile.VerticalStep = 7f;
            foreach (FormationShape shape in System.Enum.GetValues(typeof(FormationShape)))
            {
                Assert.That(profile.Slot(-1, shape), Is.EqualTo(Vector3.zero));
                for (int i = 0; i < 16; i++)
                    for (int j = -1; j < i; j++)
                        Assert.That(Vector3.Distance(profile.Slot(i, shape), profile.Slot(j, shape)),
                            Is.GreaterThanOrEqualTo(profile.Spacing * 0.9f), $"{shape} slots {i} and {j}");
            }
            Assert.That(profile.Slot(2, FormationShape.Diamond).y, Is.EqualTo(14f));
            Assert.That(profile.Slot(2, FormationShape.Escort).y, Is.LessThan(0f));
            Assert.That(profile.Slot(3, FormationShape.Escort).y, Is.GreaterThan(0f));
        }

        [Test]
        public void MixedHullsLeaveRoomForBothPilotsAcrossAllShapes()
        {
            var large = ScriptableObject.CreateInstance<ShipProfile>();
            var small = ScriptableObject.CreateInstance<ShipProfile>();
            try
            {
                large.Radius = 65f;
                small.Radius = 4f;
                profile.Spacing = 20f;
                profile.CustomSlots = new[] { Vector3.zero, Vector3.left, Vector3.left };
                lead.Ship.Motor.Profile = large;
                var a = Pilot("Heavy");
                var b = Pilot("Light");
                var c = Pilot("Light 2");
                a.Ship.Motor.Profile = large;
                b.Ship.Motor.Profile = c.Ship.Motor.Profile = small;
                foreach (FormationShape shape in System.Enum.GetValues(typeof(FormationShape)))
                {
                    flight.Setup(profile, lead.Ship, new[] { a, b, c });
                    flight.SetShape(shape);
                    flight.Tick(0f);
                    for (int i = 0; i < flight.Members.Count; i++)
                    for (int j = -1; j < i; j++)
                    {
                        SpaceShip other = j < 0 ? lead.Ship : flight.ShipAt(j);
                        Vector3 point = j < 0 ? lead.Ship.Position : flight.SlotPosition(j);
                        float radius = flight.ShipAt(i).Radius + other.Radius;
                        Assert.That(Vector3.Distance(point, flight.SlotPosition(i)),
                            Is.GreaterThanOrEqualTo(radius * 1.5f), $"{shape} slots {i} and {j}");
                    }
                }
                Assert.That(profile.Spacing, Is.EqualTo(20f));
                Assert.That(profile.CustomSlots[0], Is.EqualTo(Vector3.zero));
                Assert.That(profile.CustomSlots[2], Is.EqualTo(Vector3.left));
            }
            finally
            {
                Object.DestroyImmediate(large);
                Object.DestroyImmediate(small);
            }
        }

        [Test]
        public void LocalCommandsLeaveSharedCustomProfilesIntact()
        {
            profile.Shape = FormationShape.Custom;
            profile.CustomSlots = new[] { new Vector3(3f, -4f, -28f) };
            flight.Setup(profile, lead.Ship, null);
            flight.SetShape(FormationShape.Box);
            Assert.That(flight.Shape, Is.EqualTo(FormationShape.Box));
            Assert.That(profile.Shape, Is.EqualTo(FormationShape.Custom));
            flight.SplitPairs();
            Assert.That(flight.Shape, Is.EqualTo(FormationShape.Pairs));
            flight.Return();
            Assert.That(flight.Shape, Is.EqualTo(FormationShape.Box));
            flight.UseProfileShape();
            Assert.That(flight.SlotPosition(0), Is.EqualTo(profile.CustomSlots[0]));
            Assert.That(flight.SlotPosition(1), Is.EqualTo(profile.Slot(1, FormationShape.Wedge)));
        }

        [Test]
        public void ReplanningKeepsVelocityAndArrivesWithoutOvershoot()
        {
            var s = new FormationStation { Offset = Vector3.left * 45f, Goal = Vector3.right * 90f };
            s.Plan(4f);
            s.Pass(Vector3.up * 30f);
            s.Sample(0.35f, 0.25f);
            Vector3 position = s.Offset;
            Vector3 velocity = s.Velocity;
            Assert.That(position.y, Is.GreaterThan(0f));
            Assert.That(velocity.magnitude, Is.GreaterThan(1f));
            s.Goal = Vector3.forward * 70f;
            s.Plan(5f);
            s.Sample(0f, 0.2f);
            Assert.That(s.Offset, Is.EqualTo(position));
            Assert.That((s.Velocity - velocity).magnitude, Is.LessThan(0.0001f));
            s.Sample(1.02f, 0.2f);
            Assert.That(s.Offset, Is.EqualTo(s.Goal));
            Assert.That(s.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void RepeatingACommandDoesNotRestartTheTurnOrTheTransition()
        {
            var wing = Pilot("Wing");
            flight.Setup(profile, lead.Ship, new[] { wing });
            flight.Tick(0f);
            Vector3 start = flight.SlotPosition(0);
            lead.transform.rotation = Quaternion.Euler(0f, 170f, 0f);
            flight.Tick(0.1f);
            Assert.That(Vector3.Angle(start, flight.SlotPosition(0)), Is.EqualTo(profile.FrameTurnRate * 0.1f).Within(0.01f));
            for (int i = 0; i < 360; i++)
            {
                flight.SetShape(FormationShape.Column);
                flight.Tick(1f / 60f);
            }
            Assert.That(flight.IsChanging, Is.False);
            Vector3 end = lead.transform.rotation * profile.Slot(0, FormationShape.Column);
            Assert.That(Vector3.Distance(flight.SlotPosition(0), end), Is.LessThan(0.01f));
        }

        [Test]
        public void DetachedPairTurnsWithItsOwnLeaderAndIgnoresUnrelatedContacts()
        {
            var a = Pilot("A");
            var b = Pilot("B");
            var c = Pilot("C");
            flight.Setup(profile, lead.Ship, new[] { a, b, c });
            flight.SplitPairs();
            flight.Tick(0.01f);
            CombatBrain second = flight.ShipAt(1).GetComponent<CombatBrain>();
            SpaceShip wing = flight.ShipAt(2);
            var threat = Pilot("Hostile").Ship;
            Assert.That(flight.MayEngage(threat, wing, second.Ship, lead.Ship), Is.False);
            Assert.That(flight.MayEngage(threat, wing, second.Ship, second.Ship), Is.True);
            Assert.That(flight.MayEngage(threat, wing, second.Ship, wing), Is.True);

            Vector3 start = flight.SlotPosition(2);
            second.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            flight.Tick(0.02f);
            Assert.That(Vector3.Angle(start, flight.SlotPosition(2)), Is.LessThan(1f));
            for (int i = 0; i < 180; i++) flight.Tick(1f / 60f);
            Vector3 end = second.transform.rotation * start;
            Assert.That(Vector3.Distance(flight.SlotPosition(2), end), Is.LessThan(0.01f));
        }

        [Test]
        public void SplitRecallAndPromotionPreserveTheRoster()
        {
            var a = Pilot("A");
            var b = Pilot("B");
            var c = Pilot("C");
            lead.MoveTo(new Vector3(0f, 100f, 5000f));
            flight.Setup(profile, lead.Ship, new[] { a, b, c, a, null });
            flight.SplitPairs();
            flight.Tick(0.02f);
            Assert.That(flight.Members.Count, Is.EqualTo(3));
            Assert.That(flight.PairLeader(0), Is.SameAs(lead.Ship));
            Assert.That(flight.PairLeader(1), Is.Null);
            Assert.That(flight.PairLeader(2), Is.SameAs(flight.ShipAt(1)));
            flight.Regroup();
            flight.Tick(0.02f);
            Assert.That(flight.Order, Is.EqualTo(SquadOrder.Regroup));
            Assert.That(flight.PairLeader(2), Is.Null);
            flight.Tick(profile.RejoinTime);
            Assert.That(flight.Order, Is.EqualTo(SquadOrder.HoldFormation));

            SpaceShip successor = flight.ShipAt(0);
            lead.gameObject.SetActive(false);
            flight.Tick(0.02f);
            Assert.That(flight.Leader, Is.SameAs(successor));
            Assert.That(successor.GetComponent<CombatBrain>().OrderPoint, Is.EqualTo(lead.OrderPoint));
            Assert.That(flight.Members.Count, Is.EqualTo(2));
            lead.gameObject.SetActive(true);
            flight.Tick(0.02f);
            Assert.That(flight.Members.Count, Is.EqualTo(3));
            foreach (CombatBrain member in flight.Members)
                Assert.That(flight.ShipAt(member.Slot), Is.SameAs(member.Ship));
            flight.Profile = null;
            flight.Tick(0.02f);
            Assert.That(lead.Formation, Is.Null);
            Assert.That(flight.Members, Is.Empty);
        }
    }
}
