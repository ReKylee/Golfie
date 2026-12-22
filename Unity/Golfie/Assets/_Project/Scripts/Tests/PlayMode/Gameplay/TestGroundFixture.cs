using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Gameplay.Tests
{
    /// <summary>
    /// Puts the Playfield ball at rest on flat grass of its own, far from the Sandbox course, so a test can build its own layout.
    /// </summary>
    public abstract class TestGroundFixture : PlayfieldFixture
    {
        private const string Materials = "Assets/_Project/Data/PhysicsMaterials/";

        /// <summary>
        /// Where the ball starts on the test grass, at ground level.
        /// </summary>
        protected static readonly Vector3 Origin = new Vector3(200f, 0f, 0f);

        protected float Radius { get; private set; }

        [UnitySetUp]
        public IEnumerator MoveBallToTestGround()
        {
            Radius = Shot.GetComponent<Collider>().bounds.extents.y;
            Box(Origin + new Vector3(0f, -0.5f, 10f), new Vector3(120f, 1f, 120f), "Grass", false, Quaternion.identity);
            PlaceBall(Origin + Vector3.up * Radius);
            Body.WakeUp();
            yield return Until(Body.IsSleeping, "The ball never came to rest on the test ground.");
        }

        /// <summary>
        /// Moves the ball the way Retry does, with its motion stopped.
        /// </summary>
        protected void PlaceBall(Vector3 center)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.position = center;
            Shot.transform.position = center;
        }

        /// <summary>
        /// A Wind Field that is on. The round collected the level's parts before the test built this one, so the field
        /// takes its start state here, as Retry gives it.
        /// </summary>
        protected WindField Field(Vector3 center, Vector3 size, Vector3 direction)
        {
            BoxCollider box = Box(center, size, null, true, Quaternion.LookRotation(direction));
            box.transform.SetParent(Course.transform, true);
            var field = box.gameObject.AddComponent<WindField>();
            field.Restart();
            return field;
        }

        /// <summary>
        /// A gate 1 m high that stands on the ground at foot when it is raised, and takes its start state as Retry gives it.
        /// </summary>
        protected Gate GateAt(Vector3 foot, bool raised, float slideTime)
        {
            BoxCollider box = Box(foot + Vector3.up * 0.5f, new Vector3(4f, 1f, 0.4f), "Wall", false, Quaternion.identity);
            box.transform.SetParent(Course.transform, true);
            box.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            box.gameObject.AddComponent<MeshRenderer>();
            box.gameObject.AddComponent<Rigidbody>().isKinematic = true;
            var gate = box.gameObject.AddComponent<Gate>();
            using (var serialized = new SerializedObject(gate))
            {
                serialized.FindProperty("raisedAtStart").boolValue = raised;
                serialized.FindProperty("slideTime").floatValue = slideTime;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            gate.Restart();
            return gate;
        }

        protected IEnumerator ShootUntilStopped(Vector3 launch)
        {
            Shot.Fire(launch);
            yield return null;
            yield return Until(Body.IsSleeping, "The ball never stopped.");
        }

        protected static BoxCollider Box(Vector3 center, Vector3 size, string material, bool trigger, Quaternion rotation)
        {
            // Placed before its collider exists. Physics only learns of a moved Transform at its next step, so a collider
            // moved after it is made would sit at the origin for queries until then.
            var gameObject = new GameObject(trigger ? "Trigger" : "Box");
            gameObject.transform.SetPositionAndRotation(center, rotation);
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = size;
            box.isTrigger = trigger;
            if (material != null)
            {
                box.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(Materials + material + ".physicMaterial");
            }

            return box;
        }
    }
}
