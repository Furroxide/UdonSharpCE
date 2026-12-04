using TMPro;
using UdonSharp;
using UdonSharp.CE.NetPhysics;
using UnityEngine;
using VRC.SDKBase;

namespace RocketLeague
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ArenaChaseView : UdonSharpBehaviour
    {
        public PlayerSpawner Spawner;
        public Camera ChaseCamera;
        public GameObject LiveFeed;
        public GameObject Standby;
        public TMP_Text Telemetry;
        [Range(10, 60)] public int RefreshRate = 30;
        public float FollowDistance = 6.4f;
        public float FollowHeight = 3.1f;

        private NetVehicle _followed;
        private Vector3 _heading;
        private float _nextRender;
        private int _lastSpeed = -1;
        private int _lastBoost = -1;

        private void Start()
        {
            if (ChaseCamera != null)
                ChaseCamera.enabled = false;
            SetLive(false);
        }

        public override void PostLateUpdate()
        {
            if (ChaseCamera == null || ChaseCamera.targetTexture == null || Spawner == null)
                return;
            NetVehicle vehicle = Spawner.DriveModeActive ? Spawner.GetPlayerVehicle(Networking.LocalPlayer) : null;
            if (vehicle != _followed)
            {
                _followed = vehicle;
                _nextRender = 0f;
                _lastSpeed = -1;
                _lastBoost = -1;
                SetLive(vehicle != null);
            }
            if (vehicle == null)
                return;

            UpdateCameraPose(vehicle);
            if (Time.unscaledTime < _nextRender)
                return;
            _nextRender = Time.unscaledTime + 1f / Mathf.Clamp(RefreshRate, 10, 60);
            ChaseCamera.Render();

            int speed = Mathf.RoundToInt(vehicle.Velocity.magnitude * 3.6f);
            int boost = Mathf.RoundToInt(vehicle.BoostAmount * 100f);
            if (Telemetry != null && (speed != _lastSpeed || boost != _lastBoost))
                Telemetry.text = $"{speed:000} KM/H     /     BOOST {boost}%";
            _lastSpeed = speed;
            _lastBoost = boost;
        }

        private void UpdateCameraPose(NetVehicle vehicle)
        {
            Transform car = vehicle.transform;
            Transform cameraTransform = ChaseCamera.transform;
            Vector3 flatForward = Vector3.ProjectOnPlane(car.forward, Vector3.up);
            bool snap = _nextRender <= 0f || (cameraTransform.position - car.position).sqrMagnitude > 400f;
            if (flatForward.sqrMagnitude > .025f)
            {
                float follow = 1f - Mathf.Exp(-8f * Time.deltaTime);
                _heading = snap ? flatForward.normalized : Vector3.Slerp(_heading, flatForward.normalized, follow);
            }
            if (_heading.sqrMagnitude < .01f)
                _heading = Vector3.forward;

            Vector3 focus = car.position + Vector3.up * 1.15f;
            Vector3 offset = -_heading * FollowDistance + Vector3.up * FollowHeight;
            Vector3 position = focus + offset;
            if (Physics.SphereCast(focus, .22f, offset.normalized, out RaycastHit hit, offset.magnitude,
                                  Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                position = focus + offset.normalized * Mathf.Max(.3f, hit.distance - .18f);

            Vector3 aim = car.position + _heading * 3.2f + Vector3.up * .35f;
            cameraTransform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position));
        }

        private void OnDisable()
        {
            _followed = null;
            SetLive(false);
        }

        private void SetLive(bool live)
        {
            if (LiveFeed != null) LiveFeed.SetActive(live);
            if (Standby != null) Standby.SetActive(!live);
        }
    }
}
