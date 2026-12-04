using JetBrains.Annotations;
using TMPro;
using UdonSharp;
using UdonSharp.CE.NetPhysics;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace RocketLeague
{
    [PublicAPI]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class RocketLeagueHUD : UdonSharpBehaviour
    {
        public RocketLeagueManager Manager;
        public PlayerSpawner Spawner;
        public Transform Scoreboard;
        public TextMeshProUGUI BlueScoreText;
        public TextMeshProUGUI OrangeScoreText;
        public TextMeshProUGUI TimerText;
        public TextMeshProUGUI PhaseText;
        public TextMeshProUGUI LocalStatusText;

        public Transform BoostGauge;
        public float BoostGaugeHeight = 2.2f;
        public Slider BoostMeter;
        public Image BoostFill;
        public TextMeshProUGUI BoostText;
        public Color BoostFullColor = new Color(1f, .8f, .25f);
        public Color BoostLowColor = new Color(.3f, .38f, .43f);

        public GameObject GoalScoredPanel;
        public TextMeshProUGUI GoalScoredText;
        public TextMeshProUGUI GoalScorerText;
        public float GoalDisplayDuration = 3f;
        public GameObject CountdownPanel;
        public TextMeshProUGUI CountdownText;
        public GameObject GameOverPanel;
        public TextMeshProUGUI WinnerText;
        public GameObject OvertimePanel;
        public GameObject LobbyPanel;
        public Button StartMatchButton;
        public TextMeshProUGUI PlayerCountText;
        public Color BlueTeamColor = new Color(.27f, .8f, 1f);
        public Color OrangeTeamColor = new Color(1f, .59f, .29f);

        private NetVehicle _localVehicle;
        private float _goalDisplayTimer;
        private float _countdownTimer;
        private bool _showingCountdown;
        private bool _showingGo;
        private int _shownCountdown = -1;
        private int _shownBoostPercent = -1;
        private int _shownPlayerCount = -1;
        private int _shownLocalStatus = -99;
        private int _shownClock = -1;
        private bool _shownOvertime;

        private void Start()
        {
            HideAllOverlays();
            if (Manager != null)
                Manager.RefreshHud();
        }

        private void Update()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            bool hasLocal = local != null && local.IsValid();
            _localVehicle = hasLocal && Spawner != null ? Spawner.GetPlayerVehicle(local) : null;

            UpdateBoostMeter();
            UpdateBoostGauge(local);
            UpdateScoreboardFacing(local, hasLocal);
            UpdateLocalStatus(local, hasLocal);
            UpdateCountdown();
            UpdateGoalDisplay();
            UpdateLobbyUI();
            if (Manager != null)
                UpdateTimer(Manager.MatchTimeRemaining);
        }

        private void UpdateBoostMeter()
        {
            float boost = _localVehicle != null ? _localVehicle.BoostAmount : 0f;
            int percent = Mathf.RoundToInt(boost * 100f);
            if (percent == _shownBoostPercent)
                return;
            _shownBoostPercent = percent;
            if (BoostMeter != null) BoostMeter.value = percent / 100f;
            if (BoostFill != null) BoostFill.color = Color.Lerp(BoostLowColor, BoostFullColor, boost);
            if (BoostText != null) BoostText.text = percent.ToString();
        }

        private void UpdateBoostGauge(VRCPlayerApi local)
        {
            if (BoostGauge == null)
                return;
            bool show = _localVehicle != null && local != null && Spawner.LocalPlayerInArena;
            if (BoostGauge.gameObject.activeSelf != show)
                BoostGauge.gameObject.SetActive(show);
            if (!show)
                return;

            Vector3 anchor = _localVehicle.transform.position + Vector3.up * BoostGaugeHeight;
            BoostGauge.position = anchor;
            Vector3 away = anchor - local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            if (away.sqrMagnitude > .0001f)
                BoostGauge.rotation = Quaternion.LookRotation(away);
        }

        private void UpdateScoreboardFacing(VRCPlayerApi local, bool hasLocal)
        {
            if (Scoreboard == null || !hasLocal)
                return;
            Vector3 away = Scoreboard.position - local.GetPosition();
            away.y = 0f;
            if (away.sqrMagnitude > .01f)
                Scoreboard.rotation = Quaternion.LookRotation(away);
        }

        private void UpdateLocalStatus(VRCPlayerApi local, bool hasLocal)
        {
            if (LocalStatusText == null)
                return;

            int status = -2;
            if (hasLocal && Spawner != null && Spawner.LocalPlayerInArena)
            {
                status = _localVehicle != null ? Spawner.GetPlayerTeam(local) : -1;
                if (status >= 0 && Spawner.RequireDriveConsole && !Spawner.DriveModeActive)
                    status += 2;
            }
            if (status == _shownLocalStatus)
                return;
            _shownLocalStatus = status;

            LocalStatusText.color = Color.white;
            if (status == 0 || status == 2)
            {
                LocalStatusText.text = status == 0 ? "BLUE  /  DRIVING" : "BLUE  /  USE DRIVE";
                LocalStatusText.color = BlueTeamColor;
            }
            else if (status == 1 || status == 3)
            {
                LocalStatusText.text = status == 1 ? "ORANGE  /  DRIVING" : "ORANGE  /  USE DRIVE";
                LocalStatusText.color = OrangeTeamColor;
            }
            else
            {
                LocalStatusText.text = status == -1 ? "WAITING FOR A CAR" : "";
            }
        }

        private void UpdateCountdown()
        {
            if (!_showingCountdown)
                return;
            _countdownTimer = _showingGo || Manager == null ? _countdownTimer - Time.deltaTime : Manager.PhaseTimeRemaining;
            if (_countdownTimer <= 0f)
                HideCountdown();
            else if (!_showingGo)
                WriteCountdown(_countdownTimer);
        }

        private void WriteCountdown(float remaining)
        {
            int value = Mathf.CeilToInt(remaining);
            if (CountdownText == null || _shownCountdown == value)
                return;
            _shownCountdown = value;
            CountdownText.text = value.ToString();
        }

        private void UpdateGoalDisplay()
        {
            if (_goalDisplayTimer <= 0f)
                return;
            _goalDisplayTimer -= Time.deltaTime;
            if (_goalDisplayTimer <= 0f)
                SetPanel(GoalScoredPanel, false);
        }

        private void UpdateLobbyUI()
        {
            if (Manager == null)
                return;
            bool lobby = Manager.State == GameState.Lobby;
            SetPanel(LobbyPanel, lobby);
            if (PlayerCountText != null && lobby)
            {
                int count = Spawner != null ? Spawner.DriverCount : VRCPlayerApi.GetPlayerCount();
                if (count != _shownPlayerCount)
                {
                    _shownPlayerCount = count;
                    PlayerCountText.text = count == 1 ? "1 DRIVER READY" : $"{count} DRIVERS READY";
                }
            }

            if (StartMatchButton != null)
                StartMatchButton.interactable = Manager.CanRequestPlay && (Spawner == null || _localVehicle != null);
        }

        public void UpdateScores(int blueScore, int orangeScore)
        {
            if (BlueScoreText != null) BlueScoreText.text = blueScore.ToString();
            if (OrangeScoreText != null) OrangeScoreText.text = orangeScore.ToString();
        }

        public void UpdateTimer(float timeRemaining)
        {
            if (TimerText == null)
                return;
            bool overtime = Manager != null && Manager.State == GameState.Overtime;
            int seconds = overtime ? Mathf.FloorToInt(Manager.OvertimeElapsed) : Mathf.CeilToInt(Mathf.Max(0f, timeRemaining));
            if (seconds == _shownClock && overtime == _shownOvertime)
                return;

            _shownClock = seconds;
            _shownOvertime = overtime;
            string formatted = RocketLeagueManager.FormatTime(seconds);
            TimerText.text = overtime ? "+" + formatted : formatted;
            TimerText.color = overtime || seconds <= 30 ? OrangeTeamColor : Color.white;
        }

        public void ShowGoalScored(int defendedTeam) => ShowGoalFor(defendedTeam, GoalDisplayDuration);

        public void ShowGoalFor(int defendedTeam, float seconds)
        {
            if (seconds <= 0f)
                return;
            SetPanel(GoalScoredPanel, true);
            _goalDisplayTimer = seconds;
            bool blue = defendedTeam == 1;
            if (GoalScoredText != null)
            {
                GoalScoredText.text = "GOAL";
                GoalScoredText.color = blue ? BlueTeamColor : OrangeTeamColor;
            }
            if (GoalScorerText != null)
            {
                GoalScorerText.text = blue ? "BLUE SCORES" : "ORANGE SCORES";
                GoalScorerText.color = blue ? BlueTeamColor : OrangeTeamColor;
            }
        }

        public void ShowCountdown(float duration)
        {
            _countdownTimer = duration;
            _showingCountdown = duration > 0f;
            _showingGo = false;
            _shownCountdown = -1;
            SetPanel(CountdownPanel, _showingCountdown);
            if (_showingCountdown) WriteCountdown(duration);
        }

        public void ShowGo(float seconds)
        {
            if (seconds <= 0f)
                return;
            SetPanel(CountdownPanel, true);
            _showingCountdown = true;
            _showingGo = true;
            _countdownTimer = seconds;
            if (CountdownText != null) CountdownText.text = "GO";
        }

        public void HideCountdown()
        {
            _showingCountdown = false;
            _showingGo = false;
            SetPanel(CountdownPanel, false);
        }

        public void ShowOvertime() => SetPanel(OvertimePanel, true);

        public void ApplyMatchState(GameState state, float countdownRemaining, int winningTeam)
        {
            if (PhaseText != null)
            {
                switch (state)
                {
                    case GameState.Countdown: PhaseText.text = "KICKOFF"; break;
                    case GameState.Playing: PhaseText.text = "LIVE"; break;
                    case GameState.GoalScored: PhaseText.text = "GOAL"; break;
                    case GameState.Overtime: PhaseText.text = "GOLDEN GOAL"; break;
                    case GameState.GameOver: PhaseText.text = "FINAL"; break;
                    default: PhaseText.text = "PRACTICE"; break;
                }
            }

            if (state == GameState.Countdown) ShowCountdown(countdownRemaining);
            else HideCountdown();

            SetPanel(LobbyPanel, state == GameState.Lobby);
            SetPanel(OvertimePanel, state == GameState.Overtime);
            if (state == GameState.GameOver) ShowGameOver(winningTeam);
            else SetPanel(GameOverPanel, false);

            if (state != GameState.GoalScored)
            {
                _goalDisplayTimer = 0f;
                SetPanel(GoalScoredPanel, false);
            }
        }

        public void ShowGameOver(int winningTeam)
        {
            SetPanel(GameOverPanel, true);
            if (WinnerText == null)
                return;
            bool blue = winningTeam == 1;
            WinnerText.text = blue ? "BLUE WINS" : "ORANGE WINS";
            WinnerText.color = blue ? BlueTeamColor : OrangeTeamColor;
        }

        public void HideAllOverlays()
        {
            HideCountdown();
            SetPanel(GoalScoredPanel, false);
            SetPanel(GameOverPanel, false);
            SetPanel(OvertimePanel, false);
            SetPanel(LobbyPanel, false);
            _goalDisplayTimer = 0f;
        }

        private void SetPanel(GameObject panel, bool visible)
        {
            if (panel != null && panel.activeSelf != visible)
                panel.SetActive(visible);
        }

        public void OnStartMatchPressed()
        {
            if (Manager != null) Manager.RequestPlay();
        }

        public void OnRematchPressed() => OnStartMatchPressed();
    }
}
