using CodeJelly.BounceOrBreak.Game.Gameplay;
using CodeJelly.BounceOrBreak.Game.Gameplay.Egg;
using CodeJelly.BounceOrBreak.Game.Gameplay.Goal;
using CodeJelly.BounceOrBreak.Game.Gameplay.Score;
using CodeJelly.BounceOrBreak.Game.Scope;
using CodeJelly.BounceOrBreak.Game.Trampoline;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;
using Object = UnityEngine.Object;

namespace CodeJelly.BounceOrBreak.Tests.PlayMode
{
    /// <summary>
    /// GameScene을 열고 플레이를 진행시키는 테스트용 클래스.
    /// </summary>
    internal sealed class GameSceneDriver
    {
        #region Properties
        public Scene Scene { get; private set; }
        public GameFlowController Flow { get; private set; }
        public RoundScoreService Score { get; private set; }
        public RoundProgress Progress { get; private set; }

        /// <summary>
        /// 활성 상태인 Egg. 없으면 null.
        /// </summary>
        public EggController ActiveEgg => Object.FindFirstObjectByType<EggController>();
        #endregion


        #region Private Variables
        private const string GAME_SCENE_PATH = "Assets/01.Scenes/GameScene.unity";
        private const float TIMEOUT_SECONDS = 20f;

        private const float STOPPED_TIME_SCALE = 0f;
        private const float NORMAL_TIME_SCALE = 1f;

        /// <summary>
        /// 스폰 간격과 낙하를 기다리는 동안의 시간 배율.
        /// </summary>
        private const float FAST_TIME_SCALE = 8f;

        private EggSpawner _spawner;
        private TrampolineDrawer _drawer;
        #endregion


        #region Public Methods
        /// <summary>
        /// GameScene을 새로 열고 라운드가 시작될 때까지 기다립니다.
        /// 상태를 비교하기 전에 Egg가 스폰되지 않도록 시간을 멈춰 둡니다.
        /// </summary>
        public async UniTask Open()
        {
            Time.timeScale = STOPPED_TIME_SCALE;

#if UNITY_EDITOR
            // Build Settings에 없는 씬이므로 EditorSceneManager로 로드
            await UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GAME_SCENE_PATH, new LoadSceneParameters(LoadSceneMode.Single));
#endif

            Scene = SceneManager.GetSceneByPath(GAME_SCENE_PATH);

            IObjectResolver container = Object.FindFirstObjectByType<GameSceneScope>().Container;
            Flow = container.Resolve<GameFlowController>();
            Score = container.Resolve<RoundScoreService>();
            Progress = container.Resolve<RoundProgress>();
            _spawner = container.Resolve<EggSpawner>();
            _drawer = container.Resolve<TrampolineDrawer>();

            await WaitUntil(() => Flow.Phase.CurrentValue == GamePhase.Playing, STOPPED_TIME_SCALE, "the round to start");
        }

        /// <summary>
        /// 시간을 멈춘 채 라운드를 재시작하고 한 프레임 기다립니다.
        /// </summary>
        public async UniTask Restart()
        {
            Time.timeScale = STOPPED_TIME_SCALE;
            Flow.RestartRound();

            await UniTask.Yield();
        }

        /// <summary>
        /// 이번 라운드의 첫 Egg가 스폰될 때까지 기다립니다.
        /// </summary>
        public async UniTask WaitForFirstEgg()
        {
            await WaitUntil(() => 0 < Progress.SpawnedCount.CurrentValue, FAST_TIME_SCALE, "the first egg");
        }

        /// <summary>
        /// Egg가 어느 Trampoline에든 한 번 튕길 때까지 기다립니다.
        /// </summary>
        public async UniTask WaitForAnyBounce()
        {
            await WaitForFirstEgg();
            await WaitUntil(HasBounced, FAST_TIME_SCALE, "a bounce");
        }

        /// <summary>
        /// 활성 Egg를 같은 색의 열린 GoalPort로 옮겨 득점시킵니다.
        /// </summary>
        public async UniTask ScoreOnce()
        {
            await WaitForFirstEgg();

            int scoreBefore = Score.CurrentScore.CurrentValue;
            MoveEggToPort(true);

            await WaitUntil(() => Score.CurrentScore.CurrentValue != scoreBefore, FAST_TIME_SCALE, "a score");
        }

        /// <summary>
        /// 활성 Egg를 다른 색의 열린 GoalPort로 옮겨 GoalPort에 붙잡히게 합니다.
        /// </summary>
        public async UniTask HoldInPort()
        {
            await WaitForFirstEgg();

            Rigidbody2D body = ActiveEgg.GetComponent<Rigidbody2D>();
            MoveEggToPort(false);

            await WaitUntil(() => body.constraints == RigidbodyConstraints2D.FreezeAll, NORMAL_TIME_SCALE, "the port to hold the egg");
        }

        /// <summary>
        /// 활성 Egg를 FallDetector로 옮겨 게임오버시킵니다.
        /// </summary>
        public async UniTask Fall()
        {
            await WaitForFirstEgg();

            Collider2D boundary = Object.FindFirstObjectByType<FallDetector>().GetComponent<Collider2D>();
            ActiveEgg.transform.position = boundary.bounds.center;

            await WaitUntil(() => Flow.Phase.CurrentValue == GamePhase.GameOver, FAST_TIME_SCALE, "the game to end");
        }

        /// <summary>
        /// Egg 스폰을 멈추고 모든 Trampoline을 회수합니다.
        /// </summary>
        public void ClearStage()
        {
            _spawner.StopSpawning();
            _drawer.DespawnAll();
        }

        /// <summary>
        /// 두 점을 잇는 Straight Trampoline을 스폰합니다.
        /// </summary>
        public ITrampoline SpawnTrampoline(TrampolineConfig config, Vector2 start, Vector2 end)
        {
            return _drawer.Spawn(new TrampolineSpawnData(TrampolineType.Straight, config, new Vector2[] { start, end }));
        }

        /// <summary>
        /// 활성 Egg를 지정한 위치에서 지정한 속도로 움직이게 합니다.
        /// </summary>
        public void Launch(Vector2 position, Vector2 velocity)
        {
            Rigidbody2D body = ActiveEgg.GetComponent<Rigidbody2D>();
            body.position = position;
            body.transform.position = position;
            body.linearVelocity = velocity;
            body.angularVelocity = 0f;
        }

        public async UniTask WaitForBounce(ITrampoline trampoline)
        {
            await WaitUntil(() => 0 < trampoline.UsageCount, NORMAL_TIME_SCALE, "the trampoline to bounce the egg");
        }
        #endregion


        #region Private Methods
        /// <summary>
        /// 활성 Trampoline 중 하나라도 Egg를 튕겼는지 확인합니다.
        /// </summary>
        private static bool HasBounced()
        {
            foreach (TrampolineBase trampoline in Object.FindObjectsByType<TrampolineBase>(FindObjectsSortMode.None))
            {
                if (0 < trampoline.UsageCount)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 활성 Egg를 열린 GoalPort로 옮깁니다.
        /// </summary>
        /// <param name="isMatched">같은 색의 포트로 옮길지 여부</param>
        private void MoveEggToPort(bool isMatched)
        {
            EggController egg = ActiveEgg;

            foreach (GoalPort port in Object.FindObjectsByType<GoalPort>(FindObjectsSortMode.None))
            {
                bool isOpen = port.RequiredSpawnCount <= Progress.SpawnedCount.CurrentValue;

                if (isOpen == true && (port.TargetColor == egg.Data.Color) == isMatched)
                {
                    egg.transform.position = port.transform.position;

                    return;
                }
            }

            Assert.Fail($"No open GoalPort found for {egg.Data.Color}. Matched: {isMatched}.");
        }

        /// <summary>
        /// 조건이 참이 될 때까지 지정한 시간 배율로 기다립니다. 제한 시간을 초과하면 테스트를 실패시킵니다.
        /// </summary>
        private async UniTask WaitUntil(Func<bool> condition, float timeScale, string description)
        {
            float deadline = Time.realtimeSinceStartup + TIMEOUT_SECONDS;
            Time.timeScale = timeScale;

            while (condition() == false)
            {
                // 에디터가 포커스를 잃으면 게임이 자동 정지하므로 실패 대신 Inconclusive로 처리
                Assume.That(Flow == null || Flow.IsPaused.CurrentValue == false, "The game was paused. Keep the editor focused while the test runs.");
                Assert.Less(Time.realtimeSinceStartup, deadline, $"Timed out while waiting for {description}.");

                // Update에서 도는 Egg 스폰과의 순서가 실행마다 달라지지 않도록 LastUpdate에서 확인
                await UniTask.Yield(PlayerLoopTiming.LastUpdate);
            }
        }
        #endregion
    }
}