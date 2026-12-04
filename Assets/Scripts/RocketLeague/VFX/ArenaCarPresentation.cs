using UdonSharp;
using UdonSharp.CE.NetPhysics;
using UnityEngine;

namespace RocketLeague
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ArenaCarPresentation : UdonSharpBehaviour
    {
        public NetVehicle Vehicle;
        public Renderer[] PaintRenderers;
        public Transform[] WheelPivots;
        public TrailRenderer[] BoostTrails;
        public float WheelRadius = .43f;

        private MaterialPropertyBlock _paint;
        private bool _visible;
        private bool _boosting;

        public void SetPaint(Color color)
        {
            if (PaintRenderers == null)
                return;
            if (_paint == null)
                _paint = new MaterialPropertyBlock();
            for (int i = 0; i < PaintRenderers.Length; i++)
            {
                Renderer renderer = PaintRenderers[i];
                if (renderer == null)
                    continue;
                renderer.GetPropertyBlock(_paint);
                _paint.SetColor("_Color", color);
                renderer.SetPropertyBlock(_paint);
            }
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible)
                return;
            _visible = visible;
            if (!visible)
                SetTrails(false, true);
        }

        private void Update()
        {
            if (!_visible || Vehicle == null)
                return;

            float speed = Vector3.Dot(Vehicle.Velocity, transform.forward);
            float degrees = speed * Time.deltaTime * Mathf.Rad2Deg / Mathf.Max(.05f, WheelRadius);
            if (WheelPivots != null)
            {
                for (int i = 0; i < WheelPivots.Length; i++)
                {
                    if (WheelPivots[i] != null)
                        WheelPivots[i].Rotate(Vector3.right, degrees, Space.Self);
                }
            }
            if (_boosting != Vehicle.IsBoosting)
                SetTrails(Vehicle.IsBoosting, false);
        }

        private void SetTrails(bool emitting, bool clear)
        {
            _boosting = emitting;
            if (BoostTrails == null)
                return;
            for (int i = 0; i < BoostTrails.Length; i++)
            {
                TrailRenderer trail = BoostTrails[i];
                if (trail == null)
                    continue;
                trail.emitting = emitting;
                if (clear) trail.Clear();
            }
        }
    }
}
