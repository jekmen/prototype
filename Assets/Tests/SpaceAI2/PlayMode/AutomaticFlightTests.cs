using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceAI2.Tests
{
    public sealed class AutomaticFlightTests
    {
        private GameObject root;
        private SpaceAIWorld world;
        private FormationProfile formation;
        private ShipProfile light, heavy;
        private float originalDelta;

        [SetUp]
        public void SetUp()
        {
            originalDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            root = new GameObject("Test pilots");
            world = root.AddComponent<SpaceAIWorld>();
            formation = ScriptableObject.CreateInstance<FormationProfile>();
            world.FlightProfile = formation;
            light = ScriptableObject.CreateInstance<ShipProfile>();
            heavy = ScriptableObject.CreateInstance<ShipProfile>();
            heavy.Radius = 65f;
            heavy.CruiseSpeed = 22f;
            heavy.MaxSpeed = 30f;
            heavy.BoostSpeed = 38f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = originalDelta;
            Object.Destroy(root);
            Object.Destroy(formation);
            Object.Destroy(light);
            Object.Destroy(heavy);
            yield return null;
        }

        private CombatBrain Pilot(float x, ShipProfile hull = null)
        {
            var obj = new GameObject("Pilot");
            obj.SetActive(false);
            obj.transform.SetParent(root.transform, false);
            obj.transform.position = Vector3.right * x;
            CombatBrain pilot = obj.AddComponent<CombatBrain>();
            pilot.Ship.Motor.Profile = hull != null ? hull : light;
            pilot.Engagement = Engagement.Passive;
            obj.SetActive(true);
            return pilot;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator ConvoyRespectsEscortChainsAndManualAssignments()
        {
            var cargo = Pilot(0f, heavy);
            cargo.MoveTo(Vector3.forward * 5000f);
            var guard = Pilot(320f);
            var escort = Pilot(-320f);
            guard.Escort(cargo.Ship);
            escort.Escort(guard.Ship);
            var enemy = Pilot(-410f);
            enemy.Ship.Team = 1;
            var excluded = Pilot(-490f);
            excluded.AllowAutoFormation = false;
            var far = Pilot(3000f);
            yield return Frames(70);
            var flight = cargo.AutomaticFlight;
            Assert.That(flight, Is.Not.Null);
            Assert.That(flight.Leader, Is.SameAs(cargo.Ship));
            Assert.That(flight.Members, Has.Count.EqualTo(2));
            Assert.That(flight.Shape, Is.EqualTo(FormationShape.Escort));
            Assert.That(flight.EffectiveSpacing, Is.GreaterThan(formation.Spacing));
            Assert.That(guard.Formation, Is.SameAs(flight));
            Assert.That(escort.Formation, Is.SameAs(flight));
            Assert.That(enemy.AutomaticFlight, Is.Null);
            Assert.That(excluded.AutomaticFlight, Is.Null);
            Assert.That(far.AutomaticFlight, Is.Null);
            var manual = root.AddComponent<Formation>();
            manual.Setup(formation, guard.Ship, new[] { escort });
            yield return Frames(3);
            Assert.That(guard.AutomaticFlight, Is.Null);
            Assert.That(escort.Formation, Is.SameAs(manual));
            Assert.That(cargo.Order, Is.EqualTo(ShipOrder.MoveTo));
            Assert.That(guard.EscortTarget, Is.SameAs(cargo.Ship));
            Assert.That(escort.EscortTarget, Is.SameAs(guard.Ship));
        }

        [UnityTest]
        public IEnumerator LateEscortReplacesAVolunteerInAFullFlight()
        {
            world.FlightSize = 2;
            var cargo = Pilot(0f, heavy);
            cargo.MoveTo(Vector3.forward * 5000f);
            var volunteer = Pilot(300f);
            yield return Frames(70);
            var flight = cargo.AutomaticFlight;
            Assert.That(volunteer.Formation, Is.SameAs(flight));
            var escort = Pilot(-300f);
            escort.Escort(cargo.Ship);
            yield return Frames(70);
            Assert.That(escort.Formation, Is.SameAs(flight));
            Assert.That(flight.Members, Has.Count.EqualTo(1));
            Assert.That(volunteer.AutomaticFlight, Is.Null);
            Assert.That(volunteer.Formation, Is.Null);
            world.FlightSize = 3;
            yield return Frames(70);
            Assert.That(volunteer.Formation, Is.SameAs(flight));
            Assert.That(flight.Members, Has.Count.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator FlightPromotesSurvivorsAndReleasesIndependentOrders()
        {
            var a = Pilot(-120f);
            var b = Pilot(0f);
            var c = Pilot(120f);
            yield return Frames(70);
            var flight = a.AutomaticFlight;
            Assert.That(flight, Is.Not.Null);
            Assert.That(b.AutomaticFlight, Is.SameAs(flight));
            Assert.That(c.AutomaticFlight, Is.SameAs(flight));
            var former = flight.Leader;
            former.gameObject.SetActive(false);
            yield return Frames(2);
            Assert.That(flight.Leader, Is.Not.SameAs(former));
            Assert.That(flight.Members, Has.Count.EqualTo(1));
            Assert.That(flight.Leader.GetComponent<CombatBrain>().Formation, Is.Null);
            var wing = flight.Members[0];
            wing.MoveTo(Vector3.right * 9000f);
            yield return Frames(2);
            Assert.That(wing.Formation, Is.Null);
            Assert.That(wing.Order, Is.EqualTo(ShipOrder.MoveTo));
            former.gameObject.SetActive(true);
            yield return Frames(70);
            Assert.That(former.GetComponent<CombatBrain>().AutomaticFlight, Is.Not.Null);
            world.AutomaticFormations = false;
            yield return Frames(2);
            Assert.That(world.AutomaticFlightCount, Is.Zero);
            Assert.That(a.AutomaticFlight, Is.Null);
            Assert.That(b.AutomaticFlight, Is.Null);
            Assert.That(c.AutomaticFlight, Is.Null);
        }

        [UnityTest]
        public IEnumerator ShipsSeparateWhenAnAllianceEndsAndReformOnReturn()
        {
            var a = Pilot(-100f);
            var b = Pilot(100f);
            yield return Frames(65);
            Assert.That(a.AutomaticFlight, Is.Not.Null);
            b.Ship.Team = 1;
            yield return Frames(2);
            Assert.That(a.AutomaticFlight, Is.Null);
            Assert.That(b.AutomaticFlight, Is.Null);
            b.Ship.Team = 0;
            yield return Frames(65);
            Assert.That(a.AutomaticFlight, Is.Not.Null);
            b.Ship.Control = ShipControl.Player;
            yield return Frames(2);
            Assert.That(b.AutomaticFlight, Is.Null);
            Assert.That(a.AutomaticFlight, Is.Null);
        }

        [UnityTest]
        public IEnumerator IdleLeaderLetsAWingmanCatchUpAndPark()
        {
            var lead = Pilot(0f);
            lead.enabled = false;
            lead.GetComponent<AIPilot>().enabled = false;
            var wing = Pilot(-formation.Spacing);
            wing.Ship.Motor.Body.position = formation.Slot(0) - Vector3.forward * 100f;
            Formation flight = root.AddComponent<Formation>();
            flight.Setup(formation, lead.Ship, new[] { wing });
            yield return Frames(600);
            Assert.That(lead.Ship.Motor.Speed, Is.Zero);
            Assert.That(Vector3.Distance(wing.Ship.Position, flight.SlotPosition(0)), Is.LessThan(1.5f));
            Assert.That(wing.Ship.Motor.Speed, Is.LessThan(0.1f));
            lead.Ship.Motor.Input = new ShipInput { Throttle = 0f };
            yield return Frames(90);
            Assert.That(wing.Ship.Motor.Speed, Is.GreaterThan(10f));
        }

        [UnityTest]
        public IEnumerator OnlyMutuallyFriendlyShipsShareTheConvoy()
        {
            var trade = ScriptableObject.CreateInstance<Faction>();
            var patrol = ScriptableObject.CreateInstance<Faction>();
            var escort = ScriptableObject.CreateInstance<Faction>();
            try
            {
                Factions.SetStance(trade, patrol, Stance.Friendly);
                Factions.SetStance(trade, escort, Stance.Friendly);
                Factions.SetStance(patrol, escort, Stance.Friendly);
                var cargo = Pilot(0f, heavy);
                cargo.MoveTo(Vector3.forward * 9000f);
                var b = Pilot(-300f);
                var c = Pilot(300f);
                cargo.Ship.Faction = trade;
                b.Ship.Faction = patrol;
                c.Ship.Faction = escort;
                b.Escort(cargo.Ship);
                c.Escort(cargo.Ship);
                yield return Frames(70);
                Assert.That(cargo.AutomaticFlight.Members, Has.Count.EqualTo(2));
                Factions.SetStance(patrol, escort, Stance.Hostile);
                yield return Frames(70);
                Assert.That(cargo.AutomaticFlight.Members, Has.Count.EqualTo(1));
                Assert.That(b.AutomaticFlight, Is.Not.SameAs(c.AutomaticFlight));
            }
            finally
            {
                Object.Destroy(trade);
                Object.Destroy(patrol);
                Object.Destroy(escort);
            }
        }

        [UnityTest]
        public IEnumerator ReinforcementsBuiltAtRuntimeFlyTheirStations()
        {
            var obj = new GameObject("Reinforcement");
            obj.transform.SetParent(root.transform, false);
            obj.transform.position = Vector3.left * 120f;
            var ship = obj.AddComponent<SpaceShip>();
            ship.Profile = light;
            ship.Destructible = false;
            ship.ApplySetup();
            var pilot = ship.GetComponent<CombatBrain>();
            pilot.Engagement = Engagement.Passive;
            var leader = Pilot(120f);
            leader.MoveTo(Vector3.forward * 5000f);
            yield return Frames(150);
            Assert.That(pilot.Current, Is.TypeOf<FormationBehavior>());
            Assert.That(pilot.Formation.Leader, Is.SameAs(leader.Ship));
            Assert.That(ship.Motor.Speed, Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator OneObstacleNeedsOnePassAndAGradualReturn()
        {
            var rock = new GameObject("Rock");
            rock.transform.SetParent(root.transform, false);
            rock.transform.position = Vector3.forward * 500f;
            var obstacle = rock.AddComponent<SphereCollider>();
            obstacle.radius = 46f;

            var obj = new GameObject("Pilot");
            obj.transform.SetParent(root.transform, false);
            obj.SetActive(false);
            var pilot = obj.AddComponent<AIPilot>();
            var motor = obj.GetComponent<ShipMotor>();
            motor.Profile = light;
            obj.AddComponent<SphereCollider>().radius = light.Radius;
            obj.SetActive(true);

            int maneuvers = 0;
            pilot.ManeuverStarted += (_, _, _) => maneuvers++;
            pilot.Direct(Vector3.forward);
            float closest = float.PositiveInfinity;
            for (int i = 0; i < 780; i++)
            {
                yield return null;
                closest = Mathf.Min(closest, Vector3.Distance(motor.Body.position, rock.transform.position));
            }
            Assert.That(maneuvers, Is.EqualTo(1));
            Assert.That(closest, Is.GreaterThan(obstacle.radius + light.Radius));
            Assert.That(motor.Body.position.z, Is.GreaterThan(600f));
            Assert.That(pilot.Maneuver, Is.EqualTo(ManeuverKind.None));
            Assert.That(Vector3.Angle(obj.transform.forward, Vector3.forward), Is.LessThan(2f));
        }

        [UnityTest]
        public IEnumerator HeadOnPassKeepsItsSideAsClosureDrops()
        {
            var pilot = Pilot(0f);
            var enemy = Pilot(150f);
            var profile = ScriptableObject.CreateInstance<PilotProfile>();
            try
            {
                var c = pilot.Context;
                c.Profile = profile;
                c.Target = enemy.Ship;
                c.ToTarget = Vector3.forward * 120f;
                c.Distance = 120f;
                c.Closure = 240f;
                var pass = new MergeBehavior();
                pass.Enter(c);
                pass.Execute(c, Time.deltaTime);
                c.Closure = 1f;
                pass.Execute(c, Time.deltaTime);
                Assert.That(c.Pilot.Target, Is.Null);
                Assert.That(c.Pilot.FireTarget, Is.SameAs(enemy.Ship));
                c.Closure = -30f;
                pass.Execute(c, Time.deltaTime);
                Assert.That(pass.Finished, Is.True);
            }
            finally
            {
                Object.Destroy(profile);
            }
            yield break;
        }

        [UnityTest]
        public IEnumerator MotorAcceleratesFromRestBrakesAndRestarts()
        {
            var obj = new GameObject("Motor");
            obj.transform.SetParent(root.transform, false);
            obj.SetActive(false);
            var motor = obj.AddComponent<ShipMotor>();
            motor.Profile = light;
            obj.SetActive(true);
            yield return Frames(10);
            Assert.That(motor.Speed, Is.Zero);
            motor.Input = new ShipInput { Throttle = 1f };
            yield return Frames(20);
            Assert.That(motor.Speed, Is.InRange(1f, 20f));
            motor.Input = ShipInput.Idle;
            yield return Frames(30);
            Assert.That(motor.Speed, Is.Zero);
            motor.Input = new ShipInput { Throttle = 0f };
            yield return Frames(15);
            Assert.That(motor.Speed, Is.GreaterThan(0f));
            obj.SetActive(false);
            obj.SetActive(true);
            Assert.That(motor.Speed, Is.Zero);
        }
    }
}
