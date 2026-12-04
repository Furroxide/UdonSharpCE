using JetBrains.Annotations;
using UdonSharp;
using UnityEngine;

namespace RocketLeague
{
    /// <summary>A goal mouth with a whole-ball crossing test and local celebration effects.</summary>
    [PublicAPI]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ArenaGoal : UdonSharpBehaviour
    {
        [Tooltip("0 defends Blue, 1 defends Orange.")]
        public int Team;
        public RocketLeagueManager Manager;
        public ParticleSystem GoalExplosion;
        public Light GoalLight;
        public AudioSource GoalSound;
        public Color BlueGoalColor = new Color(.26f, .8f, 1f);
        public Color OrangeGoalColor = new Color(1f, .51f, .12f);
        public float LightFlashDuration = 1.4f;

        private BoxCollider _volume;
        private float _lightTimer;
        private float _baseLightIntensity;

        private void Start()
        {
            _volume = GetComponent<BoxCollider>();
            if (GoalLight != null)
            {
                _baseLightIntensity = GoalLight.intensity;
                GoalLight.intensity = 0f;
            }
        }

        public bool CrossesGoal(Vector3 previous, Vector3 current, float radius)
        {
            if (_volume == null) _volume = GetComponent<BoxCollider>();
            if (_volume == null)
                return false;

            Vector3 scale = transform.lossyScale;
            Vector3 localRadius = new Vector3(
                radius / Mathf.Max(.001f, Mathf.Abs(scale.x)),
                radius / Mathf.Max(.001f, Mathf.Abs(scale.y)),
                radius / Mathf.Max(.001f, Mathf.Abs(scale.z)));
            Vector3 from = transform.InverseTransformPoint(previous) - _volume.center;
            Vector3 to = transform.InverseTransformPoint(current) - _volume.center;
            Vector3 half = _volume.size * .5f;

            // The plane nearest the kickoff spot is the goal line. Score after the trailing edge
            // crosses that plane and the ball fits between the posts and under the crossbar.
            float direction = Team == 0 ? -1f : 1f;
            if (Manager != null && Manager.BallSpawnPoint != null)
            {
                float kickoff = transform.InverseTransformPoint(Manager.BallSpawnPoint.position).z - _volume.center.z;
                direction = kickoff < 0f ? 1f : -1f;
            }

            float before = from.z * direction + half.z - localRadius.z;
            float after = to.z * direction + half.z - localRadius.z;
            if (before >= 0f || after < 0f)
                return false;
            Vector3 crossing = Vector3.Lerp(from, to, -before / (after - before));

            return Mathf.Abs(crossing.x) + localRadius.x <= half.x
                   && crossing.y + localRadius.y <= half.y
                   && crossing.y - localRadius.y >= -half.y - .06f;
        }

        private void Update()
        {
            if (GoalLight == null || _lightTimer <= 0f)
                return;

            _lightTimer = Mathf.Max(0f, _lightTimer - Time.deltaTime);
            float strength = Mathf.Clamp01(_lightTimer / Mathf.Max(.01f, LightFlashDuration));
            GoalLight.intensity = _baseLightIntensity * strength * strength;
        }

        public void _TriggerGoalEffects()
        {
            Color celebration = Team == 0 ? OrangeGoalColor : BlueGoalColor;
            if (GoalExplosion != null)
            {
                ParticleSystem.MainModule main = GoalExplosion.main;
                main.startColor = new ParticleSystem.MinMaxGradient(celebration);
                GoalExplosion.Play();
            }

            if (GoalLight != null)
            {
                _lightTimer = Mathf.Max(.01f, LightFlashDuration);
                GoalLight.color = celebration;
                GoalLight.intensity = _baseLightIntensity;
            }

            if (GoalSound != null)
                GoalSound.Play();
        }
    }
}
