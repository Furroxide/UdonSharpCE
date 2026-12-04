using JetBrains.Annotations;
using UdonSharp;
using UdonSharp.CE.NetPhysics;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;

namespace RocketLeague
{
    public enum GameState
    {
        Lobby,
        Countdown,
        Playing,
        GoalScored,
        Overtime,
        GameOver
    }

    /// <summary>Owns the arena match. Clients draw the same phase from its synchronized server clock.</summary>
    [PublicAPI]
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class RocketLeagueManager : UdonSharpBehaviour
    {
        [Header("Match")]
        public float MatchDuration = 150f;
        public float CountdownDuration = 3f;
        public float GoalCelebrationDuration = 2.8f;
        public int WinScore;
        public Vector2 FieldHalfSize = new Vector2(40f, 60f);

        [Header("Arena")]
        public NetPhysicsWorld PhysicsWorld;
        public NetBall Ball;
        public ArenaGoal BlueGoal;
        public ArenaGoal OrangeGoal;
        public Transform BallSpawnPoint;
        public PlayerSpawner Spawner;
        public RocketLeagueHUD HUD;

        [Header("Audio")]
        public AudioSource GoalHorn;
        public AudioSource CountdownBeep;
        public AudioSource WhistleBlow;

        [UdonSynced] private int _blueScore;
        [UdonSynced] private int _orangeScore;
        [UdonSynced] private int _state;
        [UdonSynced] private int _phaseVersion;
        [UdonSynced] private double _phaseStart;
        [UdonSynced] private double _phaseEnd;
        [UdonSynced] private float _matchTimeRemaining;
        [UdonSynced] private bool _overtime;
        [UdonSynced] private bool _finishAfterGoal;
        [UdonSynced] private int _lastScoringTeam = -1;

        private int _appliedPhase = -1;
        private bool _receivedState;
        private bool _playRequested;
        private bool _serializationFailed;
        private float _retryAt;
        private double _emptySince = -1d;
        private Vector3 _previousBall;
        private bool _hasBallSample;
        private int _countdownBeat = -1;

        public int BlueScore => _blueScore;
        public int OrangeScore => _orangeScore;
        public GameState State => (GameState)_state;
        /// <summary>The goal end last entered, with 0 for Blue end and 1 for Orange end.</summary>
        public int LastScoringTeam => _lastScoringTeam;
        public bool IsLive => State == GameState.Playing || State == GameState.Overtime;
        public bool AllowsDriving => State == GameState.Lobby || IsLive;
        public bool CanRequestPlay => State == GameState.Lobby || State == GameState.GameOver;
        public bool HasAuthority => Networking.IsOwner(gameObject) && (PhysicsWorld == null || PhysicsWorld.IsAuthority);
        public float MatchTimeRemaining => RemainingTimeAt(Networking.GetServerTimeInSeconds());
        public float PhaseTimeRemaining => Mathf.Max(0f, (float)(_phaseEnd - Networking.GetServerTimeInSeconds()));
        public float OvertimeElapsed => State == GameState.Overtime
            ? Mathf.Max(0f, (float)(Networking.GetServerTimeInSeconds() - _phaseStart))
            : 0f;

        private void Start()
        {
            if (BlueGoal != null) BlueGoal.Manager = this;
            if (OrangeGoal != null) OrangeGoal.Manager = this;
            EnsureOwnership();
            ApplyPhase(false);
        }

        private void Update()
        {
            double now = Networking.GetServerTimeInSeconds();
            UpdateCountdownAudio(now);

            if (!HasAuthority)
                return;

            if (_serializationFailed && Time.time >= _retryAt)
            {
                _serializationFailed = false;
                RequestSerialization();
            }

            AdvanceMatch(now);
        }

        private void FixedUpdate()
        {
            if (!HasAuthority || !AllowsDriving || Ball == null)
            {
                _hasBallSample = false;
                return;
            }

            Vector3 position = Ball.Position;
            Vector3 previous = _hasBallSample ? _previousBall : position;
            _previousBall = position;
            _hasBallSample = true;

            if (IsLive)
            {
                if (BlueGoal != null && BlueGoal.CrossesGoal(previous, position, Ball.Radius))
                    OnGoalScored(0);
                else if (OrangeGoal != null && OrangeGoal.CrossesGoal(previous, position, Ball.Radius))
                    OnGoalScored(1);
            }

            if (!AllowsDriving || BallSpawnPoint == null)
                return;

            Vector3 center = BallSpawnPoint.position;
            if (IsOutsideField(position, center, FieldHalfSize))
            {
                ResetBallPosition();
                if (PhysicsWorld != null) PhysicsWorld._ResetPrediction();
            }

            if (Spawner != null)
                Spawner.RecoverVehicles(center, FieldHalfSize);
        }

        public static bool IsOutsideField(Vector3 position, Vector3 center, Vector2 halfSize)
        {
            Vector3 offset = position - center;
            return offset.y < -4f || Mathf.Abs(offset.x) > halfSize.x + 3f || Mathf.Abs(offset.z) > halfSize.y + 3f;
        }

        private void EnsureOwnership()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local != null && local.IsValid() && Networking.IsMaster && !Networking.IsOwner(gameObject))
                Networking.SetOwner(local, gameObject);
        }

        public override void OnMasterTransferred(VRCPlayerApi newMaster)
        {
            if (newMaster != null && newMaster.isLocal)
                EnsureOwnership();
        }

        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            _hasBallSample = false;
            _emptySince = -1d;
        }

        public void RequestPlay()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (NetworkCalling.InNetworkCall || !CanRequestPlay || !HasVehicle(local))
                return;

            if (HasAuthority)
                _playRequested = true;
            else
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(RequestPlayAt), _phaseVersion);
        }

        [NetworkCallable(4)]
        public void RequestPlayAt(int version)
        {
            if (HasAuthority && CanRequestPlay && version == _phaseVersion && HasVehicle(NetworkCalling.CallingPlayer))
                _playRequested = true;
        }

        private bool HasVehicle(VRCPlayerApi player)
        {
            return player != null && player.IsValid() && (Spawner == null || Spawner.GetPlayerVehicle(player) != null);
        }

        /// <summary>Starts a match or rematch using the same permission checks as the pit wall.</summary>
        public void StartMatch() => RequestPlay();

        /// <summary>Local host control for editors and other arena systems.</summary>
        public void ResetMatch()
        {
            if (HasAuthority && !NetworkCalling.InNetworkCall)
                ReturnToLobby(Networking.GetServerTimeInSeconds());
        }

        private void AdvanceMatch(double now)
        {
            if (State != GameState.Lobby && Spawner != null && Spawner.DriverCount == 0)
            {
                if (_emptySince < 0d) _emptySince = now;
                if (now - _emptySince >= 2d)
                    ReturnToLobby(now);
                return;
            }

            _emptySince = -1d;

            if (_playRequested)
            {
                _playRequested = false;
                if (CanRequestPlay && (Spawner == null || Spawner.DriverCount > 0))
                {
                    BeginMatch(now);
                    return;
                }
            }

            if (now < _phaseEnd)
                return;

            switch (State)
            {
                case GameState.Countdown:
                    SetPhase(_overtime ? GameState.Overtime : GameState.Playing, now, _matchTimeRemaining);
                    break;
                case GameState.Playing:
                    _matchTimeRemaining = 0f;
                    if (_blueScore == _orangeScore)
                    {
                        _overtime = true;
                        BeginCountdown(now);
                    }
                    else
                    {
                        SetPhase(GameState.GameOver, now, 0f);
                    }
                    break;
                case GameState.GoalScored:
                    if (_finishAfterGoal)
                        SetPhase(GameState.GameOver, now, 0f);
                    else
                        BeginCountdown(now);
                    break;
            }
        }

        private void BeginMatch(double now)
        {
            ResetScores();
            BeginCountdown(now);
        }

        private void ResetScores()
        {
            _blueScore = 0;
            _orangeScore = 0;
            _matchTimeRemaining = Mathf.Max(1f, MatchDuration);
            _lastScoringTeam = -1;
            _overtime = false;
            _finishAfterGoal = false;
        }

        private void ReturnToLobby(double now)
        {
            ResetScores();
            _playRequested = false;
            SetPhase(GameState.Lobby, now, 0f);
        }

        private void BeginCountdown(double now)
        {
            SetPhase(GameState.Countdown, now, Mathf.Max(1f, CountdownDuration));
        }

        /// <param name="defendedTeam">The end the ball entered, 0 for Blue or 1 for Orange.</param>
        public void OnGoalScored(int defendedTeam)
        {
            if (HasAuthority)
                ApplyGoalScore(defendedTeam, Networking.GetServerTimeInSeconds());
        }

        private void ApplyGoalScore(int defendedTeam, double now)
        {
            if (!IsLive || (defendedTeam != 0 && defendedTeam != 1))
                return;

            _matchTimeRemaining = RemainingTimeAt(now);
            _lastScoringTeam = defendedTeam;
            if (defendedTeam == 0) _orangeScore++;
            else _blueScore++;

            _finishAfterGoal = _overtime || (WinScore > 0 && Mathf.Max(_blueScore, _orangeScore) >= WinScore)
                               || (_matchTimeRemaining <= 0f && _blueScore != _orangeScore);
            if (!_finishAfterGoal && _matchTimeRemaining <= 0f)
                _overtime = true;
            SetPhase(GameState.GoalScored, now, Mathf.Max(1f, GoalCelebrationDuration));
        }

        private float RemainingTimeAt(double now)
        {
            if (State == GameState.Lobby)
                return Mathf.Max(1f, MatchDuration);
            if (State == GameState.Playing)
                return Mathf.Max(0f, (float)(_phaseEnd - now));
            return _matchTimeRemaining;
        }

        private void SetPhase(GameState phase, double now, float duration)
        {
            _state = (int)phase;
            _phaseStart = now;
            _phaseEnd = now + duration;
            _phaseVersion++;
            RequestSerialization();
            ApplyPhase(true);
        }

        public override void OnPostSerialization(SerializationResult result)
        {
            _serializationFailed = !result.success;
            _retryAt = Time.time + .5f;
        }

        public override void OnDeserialization()
        {
            ApplyPhase(_receivedState);
            _receivedState = true;
        }

        private void ApplyPhase(bool playEffects)
        {
            if (_appliedPhase == _phaseVersion)
                return;
            _appliedPhase = _phaseVersion;

            bool locked = !AllowsDriving;
            if (PhysicsWorld != null) PhysicsWorld.SetControlsLocked(locked);
            if (Spawner != null) Spawner.SetRoundLocked(locked);
            SetBallLocked(locked);
            _hasBallSample = false;

            if (State == GameState.Countdown || State == GameState.Lobby)
            {
                ResetBallPosition();
                if (Spawner != null) Spawner.RespawnAllPlayers();
            }

            _countdownBeat = playEffects ? -1 : Mathf.CeilToInt(PhaseTimeRemaining);
            RefreshHud();

            if (!playEffects)
                return;

            if (State == GameState.GoalScored)
            {
                ArenaGoal goal = _lastScoringTeam == 0 ? BlueGoal : OrangeGoal;
                if (goal != null) goal._TriggerGoalEffects();
                if (GoalHorn != null) GoalHorn.Play();
            }
            else if ((IsLive || State == GameState.GameOver) && WhistleBlow != null)
            {
                WhistleBlow.Play();
            }
        }

        private void SetBallLocked(bool locked)
        {
            if (Ball != null)
                Ball.SetSimulationPaused(locked);
        }

        private void ResetBallPosition()
        {
            if (Ball != null && BallSpawnPoint != null)
                Ball.Teleport(BallSpawnPoint.position, BallSpawnPoint.rotation);
            _hasBallSample = false;
        }

        private void UpdateCountdownAudio(double now)
        {
            if (State != GameState.Countdown || CountdownBeep == null)
                return;

            int beat = Mathf.CeilToInt((float)(_phaseEnd - now));
            if (beat <= 0 || beat == _countdownBeat)
                return;

            _countdownBeat = beat;
            CountdownBeep.pitch = beat == 1 ? 1.16f : .91f;
            CountdownBeep.Play();
        }

        public void RefreshHud()
        {
            if (HUD == null)
                return;

            HUD.UpdateScores(_blueScore, _orangeScore);
            HUD.UpdateTimer(MatchTimeRemaining);
            HUD.ApplyMatchState(State, PhaseTimeRemaining, _blueScore > _orangeScore ? 1 : 0);
            if (State == GameState.GoalScored)
                HUD.ShowGoalFor(_lastScoringTeam, PhaseTimeRemaining);
            if (IsLive)
                HUD.ShowGo(Mathf.Max(0f, .8f - (float)(Networking.GetServerTimeInSeconds() - _phaseStart)));
        }

        public static string FormatTime(float seconds)
        {
            int whole = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}
