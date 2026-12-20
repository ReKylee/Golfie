using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]

namespace Golfie.Gameplay
{
    /// <summary>
    /// The ball's path after a shot and the rule for when a move ends. Trace predicts the path for the aim guide.
    /// StopIfAtRest stops the real ball by the same rule the prediction ends on, so the guide ends where the ball does.
    /// Both read gravity, the physics step, the ball's Rigidbody and every collider's Physics Material from Unity.
    /// </summary>
    internal static class ShotPath
    {
        // A move ends once the ball is on the ground, slower than this in metres per second, and the push on it that no
        // wall holds back is no stronger than gravity's pull down a MaxRestSlope degree slope. The push is the slope's
        // pull plus any Wind Field's. Damping takes a share of the speed each step, so without this the ball would crawl
        // for seconds before PhysX put it to sleep. A Wind Field's push keeps the ball awake, so PhysX alone would
        // never end a move with the ball held against a wall by the wind.
        private const float StopSpeed = 0.05f;
        private const float MaxRestSlope = 2f;

        // The ball counts as on the ground when the ground is at most this far below it, in metres.
        private const float GroundGap = 0.02f;

        // Distance between the trace's ground checks, in metres.
        private const float StepLength = 0.25f;

        // Ground tilted more than about 50 degrees counts as a wall.
        private const float MinGroundNormalY = 0.65f;

        // The trace stops where the ground falls away by more than this, in metres.
        private const float MaxDrop = 1f;

        // A minute of physics steps at 50 a second. The ball stops or reaches the guide's end long before that.
        private const int MaxSteps = 3000;

        // Gravity's pull along a MaxRestSlope degree slope, as a share of gravity.
        private static readonly float MaxRestPull =
            Mathf.Sin(MaxRestSlope * Mathf.Deg2Rad) * Mathf.Cos(MaxRestSlope * Mathf.Deg2Rad);

        // Wind Fields don't overlap, so the ball touches at most one, plus a doorway's opening and frame, the ground and a
        // few walls. Each query fills it afresh, so nothing in it needs clearing between plays.
        [NoAutoStaticsCleanup]
        private static readonly Collider[] Touching = new Collider[16];

        // Portals the guide's points have room for. A path that jumps more often ends early.
        private const int MaxJumps = 4;

        // The ball's own layer. The ball and its renderer use it, and level geometry must not.
        private const string BallLayer = "GolfBall";

        /// <summary>
        /// Most points Trace writes for a guide of the given reach: one per step, one per wall and the step it cuts short,
        /// two per portal and the step it cuts short, and a few for the start and the last short step.
        /// </summary>
        internal static int Capacity(GuideReach reach) =>
            Mathf.CeilToInt(reach.Length / StepLength) + 2 * reach.Bounces + (reach.Portals ? 3 * MaxJumps : 0) + 5;

        /// <summary>
        /// Stops the ball and puts it to sleep once it is slow on the ground and nothing it can't resist pushes it.
        /// Call it every physics step. A sleeping ball means the move has ended.
        /// </summary>
        internal static void StopIfAtRest(Rigidbody body, Collider ball)
        {
            if (body.IsSleeping() || body.linearVelocity.magnitude > StopSpeed)
            {
                return;
            }

            Bounds bounds = ball.bounds;
            float radius = bounds.extents.y;
            int layers = Layers();
            float gravity = -Physics.gravity.y;
            if (Physics.Raycast(bounds.center, Vector3.down, out RaycastHit ground, radius + GroundGap,
                    layers, QueryTriggerInteraction.Ignore)
                && IsAtRest(body.linearVelocity.magnitude,
                    Unheld(Downhill(ground.normal) * gravity + WindAt(bounds.center, radius, layers), bounds.center, radius, layers),
                    gravity))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.Sleep();
            }
        }

        private static bool IsAtRest(float speed, Vector3 push, float gravity) =>
            speed <= StopSpeed && push.magnitude <= gravity * MaxRestPull;

        // Every layer the casts can hit. The ball will have left its starting spot by the time the path comes back to it.
        internal static int Layers() => Physics.DefaultRaycastLayers & ~LayerMask.GetMask(BallLayer);

        /// <summary>
        /// The flat push of the switched-on Wind Field a ball at center overlaps, or zero.
        /// </summary>
        private static Vector3 WindAt(Vector3 center, float radius, int layers)
        {
            int count = Physics.OverlapSphereNonAlloc(center, radius, Touching, layers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (Touching[i].isTrigger && Touching[i].TryGetComponent(out WindField field))
                {
                    return field.Push;
                }
            }

            return Vector3.zero;
        }

        /// <summary>
        /// Finds the doorway a ball's centre passes through between two points at most a StepLength apart.
        /// share is how much of the way it has gone when it does.
        /// </summary>
        private static bool CrossesPortal(Vector3 from, Vector3 to, float radius, int layers, out Portal portal, out float share)
        {
            int count = Physics.OverlapSphereNonAlloc(from, radius, Touching, layers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (Touching[i].isTrigger && Touching[i].TryGetComponent(out portal) && portal.IsCrossedBy(from, to, out share))
                {
                    return true;
                }
            }

            portal = null;
            share = 0f;
            return false;
        }

        /// <summary>
        /// The part of a flat push that walls touching the ball do not hold back. The second cast finds the other wall of a corner.
        /// </summary>
        private static Vector3 Unheld(Vector3 push, Vector3 center, float radius, int layers)
        {
            for (int i = 0; i < 2 && push != Vector3.zero; i++)
            {
                // The sphere is a little smaller than the ball, so it clears the ground and meets only a wall within GroundGap.
                if (!Physics.SphereCast(center, radius * 0.9f, push.normalized, out RaycastHit wall, radius * 0.1f + GroundGap,
                        layers, QueryTriggerInteraction.Ignore)
                    || wall.normal.y >= MinGroundNormalY)
                {
                    break;
                }

                Vector3 normal = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
                push -= normal * Mathf.Min(0f, Vector3.Dot(push, normal));
            }

            return push;
        }

        /// <summary>
        /// Follows a ball at rest after the given launch, one physics step at a time, and writes a ground point into path
        /// every StepLength metres from start onwards. Returns how many points it wrote. continues is true when the
        /// points end at start plus the reach's length, at the wall after the last bounce, at a portal the reach does not go
        /// through or at a drop while the ball still moves. jumps gets the index of the first point after each portal, so
        /// the line can be left out between the two doorways.
        /// </summary>
        internal static int Trace(Rigidbody body, Collider ball, Vector3 launch, float start, GuideReach reach,
            Vector3[] path, List<int> jumps, out bool continues)
        {
            continues = false;
            jumps.Clear();
            Bounds bounds = ball.bounds;
            float radius = bounds.extents.y;
            int layers = Layers();
            if (new Vector3(launch.x, 0f, launch.z) == Vector3.zero
                || !Physics.Raycast(bounds.center, Vector3.down, out RaycastHit ground, radius + MaxDrop,
                    layers, QueryTriggerInteraction.Ignore))
            {
                return 0;
            }

            Motion motion = new Motion(body, ball, launch, ground);
            // shortcut: the wind is looked up at each ground check, so the path meets a field's edge up to StepLength late.
            // Look it up where the path crosses an edge if guides through wind miss by too much.
            if (reach.WindFields)
            {
                motion.Wind = WindAt(motion.Center, radius, layers);
            }

            float dt = Time.fixedDeltaTime;
            int count = 0;
            int bouncesLeft = reach.Bounces;
            float end = start + reach.Length;
            // How far the points reach along the path, and how far the ball has got.
            float traced = 0f;
            float moved = 0f;
            for (int i = 0; i < MaxSteps; i++)
            {
                float speed = motion.Step();
                moved = Mathf.Min(moved + speed * dt, end);
                bool stopped = motion.IsStopped(speed, layers);
                bool last = stopped || moved >= end;

                // The points follow the ball in whole steps, plus a short one when it stops or reaches the end.
                while (moved - traced >= StepLength || (last && moved - traced > 0.001f))
                {
                    // Each pass adds at most two points. Only a ball touching a wall again and again as it slides along
                    // it, or jumping through portals again and again, can use them all up, so the guide ends there.
                    if (count > path.Length - 2)
                    {
                        continues = true;
                        return count;
                    }

                    float step = Mathf.Min(StepLength, moved - traced);
                    // The first point sits at start, at the ring's edge.
                    if (traced < start)
                    {
                        step = Mathf.Min(step, start - traced);
                    }

                    // The sphere is a little smaller than the ball, so it clears the ground it rolls on and meets only walls and ramps.
                    bool hitsWall = Physics.SphereCast(motion.Center, radius * 0.9f, motion.Direction, out RaycastHit wall, step,
                            layers, QueryTriggerInteraction.Ignore)
                        && wall.normal.y < MinGroundNormalY;
                    if (hitsWall)
                    {
                        step = wall.distance;
                    }

                    Vector3 next = motion.Center + motion.Direction * step;
                    if (!hitsWall)
                    {
                        // Casting down from one step above the next point finds the ground on ramps up to 45 degrees.
                        if (!Physics.Raycast(next + Vector3.up * step, Vector3.down, out ground, step + radius + MaxDrop,
                                layers, QueryTriggerInteraction.Ignore))
                        {
                            continues = true;
                            return count;
                        }

                        next = ground.point + Vector3.up * radius;
                    }

                    if (CrossesPortal(motion.Center, next, radius, layers, out Portal portal, out float share))
                    {
                        Vector3 crossing = Vector3.Lerp(motion.Center, next, share);
                        traced += step * share;
                        if (traced >= start)
                        {
                            path[count++] = crossing + Vector3.down * radius;
                        }

                        Vector3 exit = portal.Exit(crossing, next - motion.Center, out Quaternion turn);
                        if (!reach.Portals
                            || !Physics.Raycast(exit, Vector3.down, out ground, radius + MaxDrop, layers,
                                QueryTriggerInteraction.Ignore))
                        {
                            continues = true;
                            return count;
                        }

                        motion.Jump(turn, ground);
                        // A jump inside the ring leaves no line before it to separate from.
                        if (count > 0)
                        {
                            jumps.Add(count);
                        }

                        if (traced >= start)
                        {
                            path[count++] = ground.point;
                        }

                        if (reach.WindFields)
                        {
                            motion.Wind = WindAt(motion.Center, radius, layers);
                        }

                        continue;
                    }

                    if (hitsWall)
                    {
                        motion.Center = next;
                        traced += wall.distance;
                        if (traced >= start)
                        {
                            path[count++] = motion.Center + Vector3.down * radius;
                        }

                        // PhysX only bounces an impact faster than its bounce threshold. A slower touch only stops the ball
                        // going further into the wall, so it does not count towards the guide's bounces.
                        Vector3 normal = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
                        bool bounces = -Vector3.Dot(motion.Velocity, normal) > Physics.bounceThreshold;
                        if (bounces)
                        {
                            if (bouncesLeft == 0)
                            {
                                continues = true;
                                return count;
                            }

                            bouncesLeft--;
                        }

                        motion.HitWall(wall.collider.sharedMaterial, normal, bounces);
                        if (motion.IsStopped(motion.Velocity.magnitude, layers))
                        {
                            return count;
                        }

                        // The rest of the step carries on the new way, unless the ball was already pressed against
                        // the wall and got no further, which could otherwise repeat without end.
                        if (wall.distance <= 0.001f)
                        {
                            moved = traced;
                        }

                        continue;
                    }

                    traced += step;
                    if (traced >= start - 0.001f)
                    {
                        path[count++] = ground.point;
                    }

                    motion.FollowGround(ground, step);
                    if (reach.WindFields)
                    {
                        motion.Wind = WindAt(motion.Center, radius, layers);
                    }
                }

                if (stopped)
                {
                    return count;
                }

                if (moved >= end)
                {
                    continues = true;
                    return count;
                }
            }

            return count;
        }

        /// <summary>
        /// The traced ball's motion. Each step applies the rules PhysX does: gravity down the slope, damping, and ground
        /// friction, which slows a sliding ball and spins it up until it rolls. Velocity and spin are flat vectors, so a
        /// ball that leaves a wall still spinning the old way curves as it does in play, and a ball that fails to climb
        /// a ramp rolls back down.
        /// </summary>
        private struct Motion
        {
            public Vector3 Center;
            public Vector3 Velocity;
            public Vector3 Direction;
            // The flat push of the Wind Field the ball is in.
            public Vector3 Wind;

            private readonly float _radius;
            private readonly float _gravity;
            private readonly float _dt;
            // PhysX takes this share of the velocity and the spin off every step.
            private readonly float _keepSpeed;
            private readonly float _keepSpin;
            // PhysX caps the ball's spin, as a rolling speed.
            private readonly float _maxSpin;
            // How hard the ball is to spin compared with how hard it is to push: 0.4 for a solid ball.
            private readonly float _inertia;
            private readonly PhysicsMaterial _ballMaterial;

            // The velocity the ball's spin alone would roll it at. It starts at zero and matches the velocity once the ball rolls.
            private Vector3 _spin;
            // Upward speed and height during a hop.
            private float _lift;
            private float _height;
            // Extra push against the ground from meeting a slope that turns up, which adds to the next step's friction.
            private float _knock;
            private Vector3 _groundNormal;
            private PhysicsMaterial _groundMaterial;
            private float _groundFriction;
            private float _groundBounce;

            public Motion(Rigidbody body, Collider ball, Vector3 launch, RaycastHit ground)
            {
                Bounds bounds = ball.bounds;
                Center = bounds.center;
                Velocity = new Vector3(launch.x, 0f, launch.z);
                Direction = Velocity.normalized;
                Wind = Vector3.zero;
                _radius = bounds.extents.y;
                _gravity = -Physics.gravity.y;
                _dt = Time.fixedDeltaTime;
                _keepSpeed = 1f - Mathf.Min(1f, body.linearDamping * _dt);
                _keepSpin = 1f - Mathf.Min(1f, body.angularDamping * _dt);
                _maxSpin = body.maxAngularVelocity * _radius;
                _inertia = body.inertiaTensor.x / (body.mass * _radius * _radius);
                _ballMaterial = ball.sharedMaterial;
                _spin = Vector3.zero;
                _lift = launch.y;
                _height = 0f;
                _knock = 0f;
                _groundNormal = ground.normal;
                _groundMaterial = ground.collider.sharedMaterial;
                _groundFriction = CombinedFriction(_ballMaterial, _groundMaterial);
                _groundBounce = CombinedBounciness(_ballMaterial, _groundMaterial);
            }

            /// <summary>
            /// Moves the velocity and spin on by one physics step and returns the ball's speed.
            /// </summary>
            public float Step()
            {
                // The wind pushes on the ground and in the air alike.
                Velocity += Wind * _dt;
                // The most friction can change the velocity by in this step.
                float grip;
                if (_height > 0f || _lift > 0f)
                {
                    _lift = (_lift - _gravity * _dt) * _keepSpeed;
                    _height += _lift * _dt;
                    grip = 0f;
                    if (_height <= 0f)
                    {
                        // PhysX only bounces an impact faster than its bounce threshold.
                        float impact = -_lift;
                        float bounce = impact > Physics.bounceThreshold ? _groundBounce : 0f;
                        grip = _groundFriction * (1f + bounce) * impact;
                        _lift = bounce * impact;
                        _height = 0f;
                    }
                }
                else
                {
                    Velocity += Downhill(_groundNormal) * (_gravity * _dt);
                    grip = _groundFriction * (_gravity * _groundNormal.y * _dt + _knock);
                    _knock = 0f;
                }

                Velocity *= _keepSpeed;
                _spin *= _keepSpin;
                Vector3 slip = Vector3.ClampMagnitude((Velocity - _spin) / (1f + 1f / _inertia), grip);
                Velocity -= slip;
                _spin = Vector3.ClampMagnitude(_spin + slip / _inertia, _maxSpin);
                float speed = Velocity.magnitude;
                if (speed > 0f)
                {
                    Direction = Velocity / speed;
                }

                return speed;
            }

            /// <summary>
            /// True when the ball is on the ground and at rest by the rule that ends a move.
            /// </summary>
            public bool IsStopped(float speed, int layers) =>
                _height <= 0f && _lift <= 0f
                && IsAtRest(speed, Unheld(Downhill(_groundNormal) * _gravity + Wind, Center, _radius, layers), _gravity);

            /// <summary>
            /// Bounces the ball off a wall with the given flat normal.
            /// </summary>
            public void HitWall(PhysicsMaterial wallMaterial, Vector3 normal, bool bounces)
            {
                // The spin stays as it was, so the ball curves away from the wall until friction lines the two up again.
                Velocity = Bounce(Velocity, normal, bounces ? CombinedBounciness(_ballMaterial, wallMaterial) : 0f,
                    CombinedFriction(_ballMaterial, wallMaterial));
                if (Velocity != Vector3.zero)
                {
                    Direction = Velocity.normalized;
                }

                // Steps off the wall so the next cast does not meet it again at zero distance.
                Center += normal * 0.01f;
            }

            /// <summary>
            /// Puts the ball on the ground found step metres further on and takes on that ground's slope and material.
            /// </summary>
            public void FollowGround(RaycastHit ground, float step)
            {
                // Where the ground changes angle, ground that turns up meets the ball and may bounce it, and ground
                // that turns down faster than the ball falls leaves it in the air for a moment.
                float turn = Rise(Direction, ground.normal) - Rise(Direction, _groundNormal);
                if (_height <= 0f && _lift <= 0f)
                {
                    float speed = Velocity.magnitude;
                    if (turn > 0f)
                    {
                        float impact = speed * turn;
                        float bounce = impact > Physics.bounceThreshold ? _groundBounce : 0f;
                        _knock += (1f + bounce) * impact;
                        _lift = bounce * impact;
                    }
                    else if (-turn * speed * speed > _gravity * step / 2f)
                    {
                        _lift = -turn * speed;
                    }
                }

                StandOn(ground);
            }

            /// <summary>
            /// Puts the ball on the ground below a portal's exit, with its motion turned and its speed kept.
            /// </summary>
            public void Jump(Quaternion turn, RaycastHit ground)
            {
                Velocity = TurnFlat(turn, Velocity);
                _spin = TurnFlat(turn, _spin);
                Direction = TurnFlat(turn, Direction);
                StandOn(ground);
            }

            // Doorways on slopes are tilted, so the turned vector is laid flat again at its old length.
            private static Vector3 TurnFlat(Quaternion turn, Vector3 flat) =>
                Vector3.ProjectOnPlane(turn * flat, Vector3.up).normalized * flat.magnitude;

            private void StandOn(RaycastHit ground)
            {
                Center = ground.point + Vector3.up * _radius;
                _groundNormal = ground.normal;
                if (ground.collider.sharedMaterial != _groundMaterial)
                {
                    _groundMaterial = ground.collider.sharedMaterial;
                    _groundFriction = CombinedFriction(_ballMaterial, _groundMaterial);
                    _groundBounce = CombinedBounciness(_ballMaterial, _groundMaterial);
                }
            }
        }

        /// <summary>
        /// The flat velocity after a wall, worked out as PhysX does for one hit. The part of the motion into the wall
        /// reverses and shrinks by the bounciness. Friction during the hit slows the part along the wall by up to
        /// the friction times the push away from the wall.
        /// </summary>
        private static Vector3 Bounce(Vector3 velocity, Vector3 normal, float bounciness, float friction)
        {
            Vector3 into = Vector3.Project(velocity, normal);
            Vector3 along = Vector3.MoveTowards(velocity - into, Vector3.zero, friction * (1f + bounciness) * into.magnitude);
            Vector3 after = along - into * bounciness;
            after.y = 0f;
            return after;
        }

        /// <summary>
        /// The flat part of gravity's pull along the ground, as a share of gravity: zero on flat ground and pointing downhill on a slope.
        /// </summary>
        private static Vector3 Downhill(Vector3 groundNormal) =>
            new Vector3(groundNormal.x * groundNormal.y, 0f, groundNormal.z * groundNormal.y);

        /// <summary>
        /// How far the ground rises per flat metre in the given direction. Negative going downhill.
        /// </summary>
        private static float Rise(Vector3 direction, Vector3 groundNormal) =>
            -(groundNormal.x * direction.x + groundNormal.z * direction.z) / groundNormal.y;

        // shortcut: a collider without a material uses Unity's built-in default values below.
        // Read the project's default material instead if Project Settings > Physics ever sets one.
        private const float DefaultFriction = 0.6f;

        private static float CombinedFriction(PhysicsMaterial ball, PhysicsMaterial other) =>
            Combine(Friction(ball), Friction(other), FrictionCombine(ball), FrictionCombine(other));

        private static float CombinedBounciness(PhysicsMaterial ball, PhysicsMaterial other) =>
            Combine(Bounciness(ball), Bounciness(other), BounceCombine(ball), BounceCombine(other));

        private static float Bounciness(PhysicsMaterial material) => material ? material.bounciness : 0f;

        private static float Friction(PhysicsMaterial material) => material ? material.dynamicFriction : DefaultFriction;

        private static PhysicsMaterialCombine BounceCombine(PhysicsMaterial material) =>
            material ? material.bounceCombine : PhysicsMaterialCombine.Average;

        private static PhysicsMaterialCombine FrictionCombine(PhysicsMaterial material) =>
            material ? material.frictionCombine : PhysicsMaterialCombine.Average;

        /// <summary>
        /// Combines the ball's and the other collider's value the way PhysX does. When the two ask for different modes,
        /// PhysX uses the later one in the order Average, Minimum, Multiply, Maximum.
        /// </summary>
        private static float Combine(float ball, float other, PhysicsMaterialCombine ballMode, PhysicsMaterialCombine otherMode)
        {
            PhysicsMaterialCombine mode = Priority(ballMode) >= Priority(otherMode) ? ballMode : otherMode;
            return mode switch
            {
                PhysicsMaterialCombine.Minimum => Mathf.Min(ball, other),
                PhysicsMaterialCombine.Multiply => ball * other,
                PhysicsMaterialCombine.Maximum => Mathf.Max(ball, other),
                _ => (ball + other) / 2f,
            };
        }

        private static int Priority(PhysicsMaterialCombine mode)
        {
            return mode switch
            {
                PhysicsMaterialCombine.Average => 0,
                PhysicsMaterialCombine.Minimum => 1,
                PhysicsMaterialCombine.Multiply => 2,
                _ => 3,
            };
        }
    }
}
