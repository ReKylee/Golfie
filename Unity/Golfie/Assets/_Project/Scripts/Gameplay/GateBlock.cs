using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Shows whether a <see cref="Gate"/> is raised. A copy of the gate's mesh slides in and out of the ground while the
    /// gate's own mesh stays hidden, so the collider never moves. A lowered block leaves a thin strip above the ground.
    /// </summary>
    [RequireComponent(typeof(Gate), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GateBlock : MonoBehaviour
    {
        // How much of a lowered block stays above the ground, in metres. The ball rolls through it.
        private const float LoweredHeight = 0.01f;

        [Tooltip("Seconds the block takes to slide. The gate itself blocks the ball at once, so keep this short.")]
        [SerializeField, Min(0.01f)] private float slideTime = 0.15f;

        private Gate _gate;
        private Attempt _attempt;
        private Transform _block;
        private float _depth;
        private bool _jump;

        private void Start()
        {
            _gate = GetComponent<Gate>();
            MakeBlock();
            _jump = true;
            _attempt = GetComponentInParent<Course>().Attempt;
            _attempt.Restarted += Jump;
        }

        private void OnDestroy()
        {
            if (_attempt != null)
            {
                _attempt.Restarted -= Jump;
            }
        }

        // A Button switches the gate by its enabled checkbox, so the block starts to slide a frame at most behind.
        private void LateUpdate()
        {
            float target = _gate.enabled ? 0f : -_depth;
            float step = _jump ? _depth : _depth / slideTime * Time.deltaTime;
            _jump = false;
            _block.localPosition = Vector3.up * Mathf.MoveTowards(_block.localPosition.y, target, step);
        }

        // Retry may reach this before it reaches the gate, so the block waits for LateUpdate to read the gate's state.
        private void Jump()
        {
            _jump = true;
        }

        private void MakeBlock()
        {
            var authored = GetComponent<MeshRenderer>();
            Mesh mesh = GetComponent<MeshFilter>().sharedMesh;
            _depth = mesh.bounds.size.y - LoweredHeight;
            _block = new GameObject("Block").transform;
            _block.SetParent(transform, false);
            _block.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            _block.gameObject.AddComponent<MeshRenderer>().sharedMaterials = authored.sharedMaterials;
            authored.enabled = false;
        }
    }
}
