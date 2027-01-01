using NUnit.Framework;
using UnityEngine;

namespace SpaceAI2.Tests
{
    public sealed class AvoidanceTests
    {
        private readonly Vector3 forward = Vector3.forward;
        private AvoidanceManeuver turn;
        private ObstacleReading hit;
        private Random.State random;

        [SetUp]
        public void SetUp()
        {
            random = Random.state;
            turn = new AvoidanceManeuver();
            hit = new ObstacleReading
            {
                Probe = new ProbeSetup
                {
                    Forward = forward, Right = Vector3.right, Up = Vector3.up,
                    TurnDirection = forward, Radius = 10f, Range = 200f, TurnRange = 85f
                },
                Blocked = true, Normal = Vector3.up, Distance = 140f,
                FreeUp = 200f, FreeDown = 200f, FreeLeft = 200f, FreeRight = 200f
            };
        }

        [TearDown]
        public void TearDown() => Random.state = random;

        private bool Read(ObstacleReading sample) => turn.UpdateReading(sample, forward, 100f, 0.72f, 4f, 0f);

        [Test]
        public void ClearTangentDoesNotSendThePilotBackIntoTheObstacle()
        {
            Assert.That(Read(hit), Is.True);
            Vector3 escape = turn.Escape;
            var clear = new ObstacleReading();
            var blocked = new ObstacleReading { ReturnBlocked = true };
            Read(clear);
            Read(blocked);
            Read(clear);
            Assert.That(turn.Course(forward, 0.5f, 0.34f, 4f), Is.EqualTo(escape));
            Assert.That(turn.Active, Is.True);
            Assert.That(turn.ReturnRange, Is.EqualTo(200f));

            Read(clear);
            Vector3 previous = escape;
            for (int i = 0; i < 30; i++)
            {
                Vector3 course = turn.Course(forward, 1f / 60f, 0.34f, 4f);
                Assert.That(Vector3.Angle(previous, course), Is.LessThan(2f));
                Assert.That(course.y, Is.LessThanOrEqualTo(previous.y + 0.0001f));
                previous = course;
            }
            Assert.That(turn.Active, Is.False);
            Assert.That(previous, Is.EqualTo(forward));
        }

        [Test]
        public void DistantTangentKeepsAClearBankButAnUrgentHitInterruptsIt()
        {
            Vector3 bank = (forward + Vector3.up * 0.5f).normalized;
            hit.Probe.TurnDirection = bank;
            Assert.That(turn.UpdateReading(hit, bank, 100f, 0.72f, 4f, 0f), Is.False);
            hit.FreeUp = 55f;
            Assert.That(turn.UpdateReading(hit, bank, 100f, 0.72f, 4f, 0f), Is.True);
            Assert.That(turn.Side, Is.Not.EqualTo(ProbeSide.Up));
            hit.Distance = 40f;
            Assert.That(Read(hit), Is.True);
            Assert.That(turn.Braking, Is.True);
            var input = turn.Shape(new ShipInput { Pitch = -1f, Yaw = 0.75f }, 0f);
            var result = PilotSteering.Blend(new ShipInput { Pitch = 1f, Throttle = 1f }, input, 0.05f, 1f / 60f, true);
            Assert.That(result.Throttle, Is.EqualTo(-1f));
            Assert.That(result.Strafe, Is.EqualTo(0.75f));
            Assert.That(result.Pitch, Is.InRange(0f, 0.99f));
        }

        [Test]
        public void BrakesReleaseBeforeTheReturnPathOpensAndRespawnClearsRecovery()
        {
            hit.Distance = 30f;
            Read(hit);
            var blocked = new ObstacleReading { ReturnBlocked = true };
            Read(blocked);
            Assert.That(turn.Braking, Is.True);
            Read(blocked);
            Assert.That(turn.Braking, Is.False);
            Assert.That(turn.Active, Is.True);
            turn.Course(forward, 4f, 0.34f, 4f);
            Assert.That(turn.Active, Is.False);
            Read(hit);
            Read(default);
            Read(default);
            turn.Course(forward, 0.35f, 0.34f, 4f);
            turn.End();
            Assert.That(turn.Course(Vector3.left, 0.02f, 0.34f, 4f), Is.EqualTo(Vector3.left));
        }
    }
}
