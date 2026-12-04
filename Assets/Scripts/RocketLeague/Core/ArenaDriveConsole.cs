using TMPro;
using UdonSharp;
using VRC.SDKBase;

namespace RocketLeague
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ArenaDriveConsole : UdonSharpBehaviour
    {
        public PlayerSpawner Spawner;
        public TextMeshPro Label;
        private int _shown = -1;

        public override void Interact()
        {
            if (Spawner != null)
                Spawner._ToggleDriveMode();
        }

        private void Update()
        {
            if (Label == null || Spawner == null)
                return;
            int state = Spawner.DriveModeActive ? 2 : Spawner.GetPlayerVehicle(Networking.LocalPlayer) != null ? 1 : 0;
            if (state == _shown)
                return;
            _shown = state;
            Label.text = state == 2 ? "RELEASE" : state == 1 ? "DRIVE" : "WAITING";
        }
    }
}
