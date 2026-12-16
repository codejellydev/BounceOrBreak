using CodeJelly.BounceOrBreak.Game;
using CodeJelly.BounceOrBreak.Game.Gameplay.Egg;
using CodeJelly.BounceOrBreak.Game.Trampoline;
using NUnit.Framework;
using R3;
using System.Collections;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CodeJelly.BounceOrBreak.Tests.PlayMode
{
    /// <summary>
    /// 재시작이 게임을 처음 상태로 되돌리는지 검증하는 테스트 클래스.
    /// 씬을 새로 연 상태를 정답으로 삼아 재시작한 상태와 비교합니다.
    /// </summary>
    public class RoundResetTests
    {
        #region Nested Classes
        /// <summary>
        /// 재시작 직전의 게임 상황.
        /// </summary>
        public enum Situation
        {
            /// <summary>
            /// Egg가 Trampoline에 튕기고 득점한 뒤 플레이 중.
            /// </summary>
            Playing,

            /// <summary>
            /// Egg가 Trampoline에 튕기고 득점한 뒤 정지 중.
            /// </summary>
            Paused,

            /// <summary>
            /// 색이 다른 GoalPort에 Egg가 붙잡혀 있는 중.
            /// </summary>
            Holding,

            /// <summary>
            /// 게임오버.
            /// </summary>
            GameOver
        }
        #endregion


        #region Private Variables
        private const int REPEAT_COUNT = 50;
        private const int EVENT_REPEAT_COUNT = 3;

        private GameSceneDriver _driver;
        private StateReader _reader;
        private string _savedRecord;
        #endregion


        #region Public Methods
        [SetUp]
        public void SetUp()
        {
            _driver = new GameSceneDriver();
            _reader = new StateReader();

            // 게임오버가 이 PC의 실제 최고 점수를 바꿀 수 있으므로 보관
            _savedRecord = PlayerPrefs.GetString(GameConstants.Score.Keys.REPOSITORY_KEY, null);
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;

            if (string.IsNullOrEmpty(_savedRecord) == true)
            {
                PlayerPrefs.DeleteKey(GameConstants.Score.Keys.REPOSITORY_KEY);
            }
            else
            {
                PlayerPrefs.SetString(GameConstants.Score.Keys.REPOSITORY_KEY, _savedRecord);
            }

            PlayerPrefs.Save();
        }

        /// <summary>
        /// 어떤 상황에서 재시작해도 씬을 새로 연 상태와 같습니다.
        /// </summary>
        [UnityTest]
        public IEnumerator RestartRound_AfterPlay_MatchesFreshScene([Values] Situation situation)
        {
            yield return _driver.Open();
            StateSnapshot expected = _reader.Read(_driver.Scene, _driver.Flow);

            yield return Advance(situation);
            yield return _driver.Restart();

            StateSnapshot actual = _reader.Read(_driver.Scene, _driver.Flow);

            Assert.IsEmpty(actual.GetDifference(expected));
        }

        /// <summary>
        /// 재시작한 뒤 Pool에서 다시 꺼낸 Egg는 처음 스폰된 Egg와 같은 상태입니다.
        /// </summary>
        [UnityTest]
        public IEnumerator RestartRound_ReusedEgg_MatchesFirstEgg([Values] Situation situation)
        {
            yield return _driver.Open();
            yield return _driver.WaitForFirstEgg();
            StateSnapshot expected = _reader.Read(_driver.ActiveEgg.gameObject);

            yield return Advance(situation);
            yield return _driver.Restart();
            yield return _driver.WaitForFirstEgg();

            StateSnapshot actual = _reader.Read(_driver.ActiveEgg.gameObject);

            Assert.IsEmpty(actual.GetDifference(expected));
        }

        /// <summary>
        /// 재시작을 반복해도 상태가 어긋나지 않고 오브젝트가 늘지 않습니다.
        /// </summary>
        [UnityTest]
        public IEnumerator RestartRound_Repeated_DoesNotDrift()
        {
            yield return _driver.Open();
            StateSnapshot expected = _reader.Read(_driver.Scene, _driver.Flow);
            yield return _driver.WaitForFirstEgg();
            int expectedCount = CountObjects();

            for (int i = 1; i <= REPEAT_COUNT; i++)
            {
                yield return _driver.Restart();
                StateSnapshot actual = _reader.Read(_driver.Scene, _driver.Flow);
                Assert.IsEmpty(actual.GetDifference(expected), $"State differs after restart {i}.");

                yield return _driver.WaitForFirstEgg();
                Assert.AreEqual(expectedCount, CountObjects(), $"Object count changed after restart {i}.");
            }
        }

        /// <summary>
        /// 재시작을 반복해도 득점과 게임오버는 한 번씩만 처리됩니다.
        /// </summary>
        [UnityTest]
        public IEnumerator RestartRound_Repeated_HandlesEventsOnce()
        {
            yield return _driver.Open();

            for (int i = 0; i < EVENT_REPEAT_COUNT; i++)
            {
                yield return _driver.WaitForFirstEgg();
                yield return _driver.Restart();
            }

            yield return _driver.ScoreOnce();
            Assert.AreEqual(GameConstants.Score.MATCHED, _driver.Score.CurrentScore.CurrentValue);

            yield return _driver.Restart();

            int endedCount = 0;

            using (_driver.Flow.OnRoundEnded.Subscribe(_ => endedCount++))
            {
                yield return _driver.Fall();
                yield return null;
            }

            Assert.AreEqual(1, endedCount);
        }
        #endregion


        #region Private Methods
        /// <summary>
        /// Pool에 있는 것을 포함한 Egg와 Trampoline의 개수를 반환합니다.
        /// </summary>
        private static int CountObjects()
        {
            return Object.FindObjectsByType<EggController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length
                 + Object.FindObjectsByType<TrampolineBase>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }

        /// <summary>
        /// 지정한 상황까지 플레이를 진행합니다.
        /// </summary>
        private IEnumerator Advance(Situation situation)
        {
            switch (situation)
            {
                case Situation.Playing:
                case Situation.Paused:
                    yield return _driver.WaitForBounce();
                    yield return _driver.ScoreOnce();
                    break;

                case Situation.Holding:
                    yield return _driver.HoldInPort();
                    break;

                case Situation.GameOver:
                    yield return _driver.Fall();
                    break;
            }

            if (situation == Situation.Paused)
            {
                _driver.Flow.Pause();
            }
        }
        #endregion
    }
}