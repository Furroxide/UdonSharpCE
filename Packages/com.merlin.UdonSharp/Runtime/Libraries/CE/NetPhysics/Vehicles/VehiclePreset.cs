using JetBrains.Annotations;
using UnityEngine;

namespace UdonSharp.CE.NetPhysics
{
    /// <summary>
    /// Reusable physics preset for <see cref="NetVehicle"/> tuning.
    /// </summary>
    [PublicAPI]
    [CreateAssetMenu(fileName = "VehiclePreset", menuName = "CE/NetPhysics/VehiclePreset")]
    public class VehiclePreset : ScriptableObject
    {
        [Header("Dimensions")]
        [Tooltip("Collider size in world metres. Visual and prefab scale are accounted for automatically.")]
        public Vector3 CollisionSize = new Vector3(1.8f, 0.5f, 3.5f);
        public Vector3 CenterOfMass = new Vector3(0, -0.2f, 0.1f);

        [Header("Performance")]
        public float Mass = 180f;
        public float MaxSpeed = 30f;
        public float AccelerationTime = 2f;
        public float BrakeTime = 1f;

        [Header("Handling")]
        public float TurnRadius = 8f;
        public float DriftFriction = 0.3f;
        public float GripFriction = 0.95f;

        [Header("Aerial")]
        public float JumpForce = 800f;

        public void ApplyTo(NetVehicle vehicle)
        {
            if (vehicle == null)
                return;

            var box = vehicle.GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 scale = vehicle.transform.lossyScale;
                box.size = new Vector3(
                    Mathf.Max(.01f, CollisionSize.x) / Mathf.Max(.001f, Mathf.Abs(scale.x)),
                    Mathf.Max(.01f, CollisionSize.y) / Mathf.Max(.001f, Mathf.Abs(scale.y)),
                    Mathf.Max(.01f, CollisionSize.z) / Mathf.Max(.001f, Mathf.Abs(scale.z)));
            }

            var rb = vehicle.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = Mathf.Max(.01f, Mass);
                rb.centerOfMass = CenterOfMass;
            }

            vehicle.AccelerationCurve = GenerateAccelCurve();
            vehicle.BrakingCurve = GenerateBrakeCurve();
            vehicle.SteeringCurve = GenerateSteeringCurve();
            vehicle.LateralFrictionCurve = GenerateFrictionCurve();

            float accelTime = Mathf.Max(0.1f, AccelerationTime);
            float brakeTime = Mathf.Max(0.1f, BrakeTime);

            float mass = Mathf.Max(.01f, Mass);
            float speed = Mathf.Max(0f, MaxSpeed);
            vehicle.MaxThrottle = mass * speed / accelTime;
            vehicle.MaxBrake = mass * speed / brakeTime;
            vehicle.MaxDriveSpeed = speed;
            vehicle.GroundTurnRadius = Mathf.Max(0f, TurnRadius);
            vehicle.JumpImpulse = JumpForce;
        }

        private AnimationCurve GenerateAccelCurve()
        {
            return AnimationCurve.Linear(0f, 1f, MaxSpeed, 0.2f);
        }

        private AnimationCurve GenerateBrakeCurve()
        {
            return AnimationCurve.Linear(0f, 1f, MaxSpeed, 1f);
        }

        private AnimationCurve GenerateSteeringCurve()
        {
            // High speed => reduced steering.
            return AnimationCurve.Linear(0f, 1f, MaxSpeed, 0.3f);
        }

        private AnimationCurve GenerateFrictionCurve()
        {
            // Ratio closer to 1 => more sideways => lower friction.
            var curve = new AnimationCurve();
            curve.AddKey(0f, GripFriction);
            curve.AddKey(1f, DriftFriction);
            return curve;
        }
    }
}
