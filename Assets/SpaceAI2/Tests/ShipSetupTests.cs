using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SpaceAI2.Tests
{
    public sealed class ShipSetupTests
    {
        private GameObject instance;

        private SpaceShip LoadShip(string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/SpaceAI2/Prefabs/{name}.prefab");
            Assert.That(prefab, Is.Not.Null);
            instance = Object.Instantiate(prefab);
            return instance.GetComponent<SpaceShip>();
        }

        [TearDown]
        public void TearDown()
        {
            if (instance != null) Object.DestroyImmediate(instance);
        }

        [Test]
        public void ReapplyPreservesMountsAndClearsEmptyProfiles()
        {
            SpaceShip ship = LoadShip("Player Fighter");
            ShipGun gun = ship.GetComponent<ShipGun>();
            MissileLauncher launcher = ship.GetComponent<MissileLauncher>();
            WeaponProfile gunProfile = ship.Weapon;
            MissileProfile missile = ship.Missile;
            Assert.That(gunProfile, Is.Not.Null);
            Assert.That(missile, Is.Not.Null);
            var barrels = gun.Muzzles;
            var rails = launcher.Hardpoints;
            launcher.LockTarget = ship;
            ship.Weapon = null;
            ship.Missile = null;
            ship.ApplySetup();
            Assert.That(gun.Weapon, Is.Null);
            Assert.That(launcher.Missile, Is.Null);
            Assert.That(launcher.LockTarget, Is.Null);
            Assert.That(launcher.LockProgress, Is.Zero);
            Assert.That(launcher.CanLaunch, Is.False);
            ship.Weapon = gunProfile;
            ship.Missile = missile;
            ship.ApplySetup();
            ship.ApplySetup();
            Assert.That(gun.Weapon, Is.SameAs(gunProfile));
            Assert.That(launcher.Missile, Is.SameAs(missile));
            Assert.That(gun.Muzzles, Is.EqualTo(barrels));
            Assert.That(launcher.Hardpoints, Is.EqualTo(rails));
            Assert.That(ship.GetComponents<ShipGun>(), Has.Length.EqualTo(1));
            Assert.That(ship.GetComponents<MissileLauncher>(), Has.Length.EqualTo(1));
        }

        [Test]
        public void ManualShipKeepsItsOwnLoadout()
        {
            SpaceShip ship = LoadShip("Fighter");
            ShipGun gun = ship.GetComponent<ShipGun>();
            WeaponProfile original = gun.Weapon;
            ship.Profile = null;
            ship.Weapon = null;
            ship.ApplySetup();
            Assert.That(gun.Weapon, Is.SameAs(original));
        }

        [Test]
        public void SharedFactionOverridesTeamUntilOneFactionIsCleared()
        {
            SpaceShip ship = LoadShip("Fighter");
            SpaceShip other = Object.Instantiate(ship);
            try
            {
                other.Team = ship.Team + 1;
                Assert.That(ship.IsAlly(other), Is.True);
                Assert.That(ship.IsEnemy(other), Is.False);
                other.Faction = null;
                Assert.That(ship.IsEnemy(other), Is.True);
                other.Team = ship.Team;
                Assert.That(ship.IsEnemy(other), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(other.gameObject);
            }
        }

        [TestCase("Fighter", 7)]
        [TestCase("Fighter Red", 7)]
        [TestCase("Player Fighter", 7)]
        public void FighterLodsKeepThreeCompleteLevels(string name, int nearRenderers)
        {
            SpaceShip ship = LoadShip(name);
            LOD[] lods = ship.GetComponentInChildren<LODGroup>().GetLODs();
            Assert.That(lods, Has.Length.EqualTo(3));
            Assert.That(lods[0].renderers, Has.Length.EqualTo(nearRenderers));
            foreach (LOD level in lods)
            {
                Assert.That(level.renderers, Is.Not.Empty);
                foreach (Renderer renderer in level.renderers)
                {
                    Assert.That(renderer, Is.Not.Null);
                    Assert.That(renderer.sharedMaterial, Is.Not.Null);
                    Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
                }
            }
        }

        [Test]
        public void BastionHasUnitRootAndFullSizeColliders()
        {
            SpaceShip ship = LoadShip("Bastion");
            Assert.That(ship.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(ship.GetComponent<ShipBank>().Visual.lossyScale.x, Is.EqualTo(1.2f).Within(.0001f));
            Assert.That(ship.GetComponentsInChildren<ShipTurret>(true), Has.Length.EqualTo(8));
            BoxCollider[] boxes = ship.GetComponents<BoxCollider>();
            Assert.That(boxes, Has.Length.EqualTo(11));
            Assert.That(System.Array.Exists(boxes, box =>
                Mathf.Abs(box.center.z + 11.52f) < .001f && Mathf.Abs(box.size.x - 7.68f) < .001f), Is.True);
        }

        [TestCase(0f)]
        [TestCase(80f)]
        [TestCase(-110f)]
        public void LeadMeetsCrossingTarget(float lateralSpeed)
        {
            Vector3 offset = Vector3.forward * 600f;
            Vector3 relativeVelocity = Vector3.right * lateralSpeed;
            Assert.That(Ballistics.Intercept(offset, relativeVelocity, Vector3.zero, 400f, out Vector3 aim, out float time), Is.True);
            Assert.That(time, Is.GreaterThan(0f));
            Assert.That(Vector3.Distance(aim * (400f * time), offset + relativeVelocity * time), Is.LessThan(.001f));
        }

        [Test]
        public void FasterEscapingTargetHasNoIntercept()
        {
            Assert.That(Ballistics.Intercept(Vector3.forward * 100f, Vector3.forward * 200f,
                Vector3.zero, 150f, out _, out _), Is.False);
        }
    }
}
