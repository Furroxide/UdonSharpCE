using TMPro;
using UdonSharp;
using VRC.SDKBase;

namespace RocketLeague
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MatchStarter : UdonSharpBehaviour
    {
        public RocketLeagueManager Manager;
        public bool UseColliderTrigger;
        public bool UseInteract = true;
        public TextMeshPro Label;
        private int _shownPhase = -1;
        private bool _shownCanPlay;

        private void Update()
        {
            if (Label == null || Manager == null)
                return;

            bool canPlay = Manager.Spawner == null || Manager.Spawner.GetPlayerVehicle(Networking.LocalPlayer) != null;
            if ((int)Manager.State == _shownPhase && _shownCanPlay == canPlay)
                return;

            _shownPhase = (int)Manager.State;
            _shownCanPlay = canPlay;
            if (!Manager.CanRequestPlay) Label.text = "MATCH LIVE";
            else if (!canPlay) Label.text = "CAR NEEDED";
            else Label.text = Manager.State == GameState.GameOver ? "PLAY AGAIN" : "START MATCH";
        }

        public override void Interact()
        {
            if (UseInteract)
                TriggerStartMatch();
        }

        public override void OnPlayerTriggerEnter(VRCPlayerApi player)
        {
            if (UseColliderTrigger && player != null && player.isLocal && player.IsValid())
                TriggerStartMatch();
        }

        public void TriggerStartMatch()
        {
            if (Manager != null)
                Manager.RequestPlay();
        }

        public void TriggerResetMatch()
        {
            if (Manager != null)
                Manager.ResetMatch();
        }
    }
}
