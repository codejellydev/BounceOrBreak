using CodeJelly.BounceOrBreak.Game.Trampoline;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using System.Threading.Tasks;
using UnityEngine;

namespace CodeJelly.BounceOrBreak.Tests.PlayMode
{
    /// <summary>
    /// Trampoline이 Egg를 닿은 면 바깥으로 튕기는지 검증하는 테스트 클래스.
    /// </summary>
    public class TrampolineBounceTests
    {
        #region Nested Classes
        /// <summary>
        /// Egg가 다가오는 쪽.
        /// </summary>
        public enum Side
        {
            Left,
            Right
        }
        #endregion


        #region Private Variables
        private const string CONFIG_PATH = "Assets/08.Configs/Trampoline/DefaultTrampolineConfig.asset";

        private const float LINE_LENGTH = 2.5f;

        /// <summary>
        /// 스폰 지점과 GoalPort를 피한 Trampoline의 중심.
        /// </summary>
        private static readonly Vector2 LINE_CENTER = new Vector2(0f, 1.75f);

        private const float SIDE_START_HEIGHT = 2.2f;
        private const float SIDE_START_GAP = 0.6f;

        /// <summary>
        /// Egg 반지름과 Trampoline 두께 절반의 합(0.375)보다 조금 커서, 윗면에 닿기 직전인 거리.
        /// </summary>
        private const float SURFACE_GAP = 0.38f;

        /// <summary>
        /// Egg 반지름과 Trampoline 두께 절반의 합(0.375)보다 작아서, 선과 이미 겹친 거리.
        /// </summary>
        private const float OVERLAP_GAP = 0.3f;

        private const float LEAVING_SPEED = 2f;
        private const float WATCH_SECONDS = 0.3f;

        /// <summary>
        /// 튕긴 것으로 취급할 최소 거리.
        /// </summary>
        private const float MIN_BOUNCE_DISTANCE = 1f;

        private static readonly Vector2 SLOW_VELOCITY = new Vector2(1f, -1f);
        private static readonly Vector2 RISING_VELOCITY = new Vector2(0f, 8f);

        private GameSceneDriver _driver;
        private TrampolineConfig _config;
        private TrampolineConfig _configCopy;
        private ITrampoline _trampoline;
        #endregion


        #region Public Methods
        [SetUp]
        public void SetUp()
        {
            _driver = new GameSceneDriver();

#if UNITY_EDITOR
            _config = UnityEditor.AssetDatabase.LoadAssetAtPath<TrampolineConfig>(CONFIG_PATH);
#endif

            Assert.IsNotNull(_config, $"No TrampolineConfig found at {CONFIG_PATH}.");
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;

            if (_configCopy != null)
            {
                Object.Destroy(_configCopy);
                _configCopy = null;
            }
        }

        /// <summary>
        /// 세로 Trampoline은 Egg를 온 쪽으로 튕깁니다.
        /// </summary>
        [Test]
        public async Task VerticalTrampoline_EggFromEitherSide_BouncesAway([Values] Side side, [Values] bool isReversed)
        {
            await BounceFromSide(90f, side, isReversed);
        }

        /// <summary>
        /// 기울어진 Trampoline은 위를 향한 면에 닿은 Egg를 그 면 바깥으로 튕깁니다.
        /// </summary>
        [Test]
        public async Task SteepTrampoline_EggOnUpperFace_BouncesAway([Values(75f, 85f, 95f, 105f)] float angle, [Values] bool isReversed)
        {
            // 선의 위쪽이 오른쪽으로 기울면 위를 향한 면은 왼쪽
            Side upperSide = (angle < 90f) ? Side.Left : Side.Right;

            await BounceFromSide(angle, upperSide, isReversed);
        }

        /// <summary>
        /// 올라가면서 세로 Trampoline에 닿은 Egg도 튕깁니다.
        /// </summary>
        [Test]
        public async Task VerticalTrampoline_RisingEgg_BouncesAway()
        {
            Vector2 start = new Vector2(LINE_CENTER.x, LINE_CENTER.y - LINE_LENGTH * 0.5f);
            Vector2 end = new Vector2(LINE_CENTER.x, LINE_CENTER.y + LINE_LENGTH * 0.5f);
            Vector2 position = new Vector2(LINE_CENTER.x - SIDE_START_GAP, start.y + 0.5f);

            await SpawnAndLaunch(start, end, position, new Vector2(1f, 3f));
            await AssertMovesAway(start, end, position);
        }

        /// <summary>
        /// 세로에 가까운 Trampoline의 윗끝에 떨어진 Egg는 위로 튕깁니다.
        /// </summary>
        [Test]
        public async Task SteepTrampoline_EggOnTopEnd_BouncesUp([Values(88f, 90f, 92f)] float angle, [Values] bool isReversed)
        {
            GetLine(angle, out Vector2 start, out Vector2 end);
            Vector2 top = (start.y < end.y) ? end : start;

            await SpawnAndLaunch(isReversed ? end : start, isReversed ? start : end, top + Vector2.up, Vector2.down);

            // 튕김 힘은 다음 물리 스텝에 속도로 반영됨
            await UniTask.WaitForFixedUpdate();
            Vector2 velocity = _driver.ActiveEgg.GetComponent<Rigidbody2D>().linearVelocity;

            Assert.Greater(velocity.y, 0f, $"The egg did not bounce up. Velocity after bounce: {velocity}.");
        }

        /// <summary>
        /// 멀어지던 Egg와 겹치게 놓인 Trampoline은 Egg를 가던 쪽으로 한 번 튕깁니다.
        /// </summary>
        [Test]
        public async Task Trampoline_DrawnOnLeavingEgg_BouncesAway([Values(0f, 90f)] float angle, [Values] bool isNormalBiasOff)
        {
            if (isNormalBiasOff == true)
            {
                _config = CopyConfigWithoutNormalBias();
            }

            GetLine(angle, out Vector2 start, out Vector2 end);
            Vector2 direction = (end - start).normalized;
            Vector2 awayDirection = new Vector2(-direction.y, direction.x);
            Vector2 position = LINE_CENTER + awayDirection * OVERLAP_GAP;

            await PlaceTrampoline(start, end);
            _driver.Launch(position, awayDirection * LEAVING_SPEED);

            await UniTask.WaitForFixedUpdate();

            Assert.AreEqual(1, _trampoline.UsageCount, "The trampoline pushed the egg without bouncing it.");

            await AssertMovesAway(start, end, position);
        }

        /// <summary>
        /// 면과 나란히 움직이며 닿은 Egg도 튕깁니다.
        /// </summary>
        [Test]
        public async Task GentleTrampoline_EggSlidingOnSurface_BouncesAway()
        {
            GetLine(0f, out Vector2 start, out Vector2 end);
            Vector2 position = LINE_CENTER + new Vector2(-0.5f, SURFACE_GAP);

            await PlaceTrampoline(start, end);

            // 중력이 있으면 닿는 순간의 속도가 실행마다 달라 나란한 접촉을 재현하지 못함
            _driver.ActiveEgg.GetComponent<Rigidbody2D>().gravityScale = 0f;

            await LaunchAndWaitForBounce(position, new Vector2(SLOW_VELOCITY.x * 3f, 0f));
            await AssertMovesAway(start, end, position);
        }

        /// <summary>
        /// 아래에서 올라온 Egg는 Trampoline을 통과합니다.
        /// </summary>
        [Test]
        public async Task GentleTrampoline_EggFromBelow_PassesThrough([Values(0f, 45f)] float angle)
        {
            GetLine(angle, out Vector2 start, out Vector2 end);

            await PlaceTrampoline(start, end);
            _driver.Launch(LINE_CENTER + Vector2.down, RISING_VELOCITY);

            float deadline = Time.time + WATCH_SECONDS;

            while (Time.time < deadline)
            {
                await UniTask.WaitForFixedUpdate();
            }

            Assert.AreEqual(0, _trampoline.UsageCount, "The trampoline bounced an egg coming from below.");
            Assert.Greater(_driver.ActiveEgg.transform.position.y, LINE_CENTER.y, "The egg did not pass through the trampoline.");
        }

        /// <summary>
        /// 완만한 Trampoline에 위에서 떨어진 Egg는 위로 튕깁니다.
        /// </summary>
        [Test]
        public async Task GentleTrampoline_EggFromAbove_BouncesUp([Values(0f, 45f)] float angle)
        {
            GetLine(angle, out Vector2 start, out Vector2 end);

            await SpawnAndLaunch(start, end, LINE_CENTER + Vector2.up, Vector2.down);

            // 튕김 힘은 다음 물리 스텝에 속도로 반영됨
            await UniTask.WaitForFixedUpdate();
            Vector2 velocity = _driver.ActiveEgg.GetComponent<Rigidbody2D>().linearVelocity;

            Assert.Greater(velocity.y, 0f, $"The egg did not bounce up. Velocity after bounce: {velocity}.");
        }
        #endregion


        #region Private Methods
        /// <summary>
        /// LINE_CENTER를 지나고 지정한 각도(도)로 기운 Trampoline의 양 끝을 구합니다.
        /// </summary>
        private static void GetLine(float angle, out Vector2 start, out Vector2 end)
        {
            Vector2 direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            start = LINE_CENTER - direction * LINE_LENGTH * 0.5f;
            end = LINE_CENTER + direction * LINE_LENGTH * 0.5f;
        }

        /// <summary>
        /// 선에서 position까지의 거리를 reference가 있는 쪽을 양수로 하여 반환합니다.
        /// </summary>
        private static float GetSignedDistance(Vector2 start, Vector2 end, Vector2 position, Vector2 reference)
        {
            Vector2 direction = (end - start).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x);

            if (Vector2.Dot(normal, reference - start) < 0f)
            {
                normal = -normal;
            }

            return Vector2.Dot(normal, position - start);
        }

        private TrampolineConfig CopyConfigWithoutNormalBias()
        {
            _configCopy = Object.Instantiate(_config);

#if UNITY_EDITOR
            UnityEditor.SerializedObject serializedConfig = new UnityEditor.SerializedObject(_configCopy);
            serializedConfig.FindProperty("_normalBias").floatValue = 0f;
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
#endif

            Assert.AreEqual(0f, _configCopy.NormalBias, "Could not turn off the normal bias of the config copy.");

            return _configCopy;
        }

        /// <summary>
        /// 옆에서 느리게 다가온 Egg가 온 쪽으로 튕기는지 확인합니다.
        /// </summary>
        private async UniTask BounceFromSide(float angle, Side side, bool isReversed)
        {
            GetLine(angle, out Vector2 start, out Vector2 end);

            Vector2 direction = (end - start).normalized;
            float lineX = LINE_CENTER.x + (SIDE_START_HEIGHT - LINE_CENTER.y) * direction.x / direction.y;
            float sign = (side == Side.Left) ? -1f : 1f;
            Vector2 position = new Vector2(lineX + sign * SIDE_START_GAP, SIDE_START_HEIGHT);
            Vector2 velocity = new Vector2(-sign * SLOW_VELOCITY.x, SLOW_VELOCITY.y);

            await SpawnAndLaunch(isReversed ? end : start, isReversed ? start : end, position, velocity);
            await AssertMovesAway(start, end, position);
        }

        private async UniTask SpawnAndLaunch(Vector2 start, Vector2 end, Vector2 position, Vector2 velocity)
        {
            await PlaceTrampoline(start, end);
            await LaunchAndWaitForBounce(position, velocity);
        }

        /// <summary>
        /// GameScene을 열고 기존 Trampoline을 회수한 뒤, 테스트할 Trampoline 하나만 스폰합니다.
        /// </summary>
        private async UniTask PlaceTrampoline(Vector2 start, Vector2 end)
        {
            await _driver.Open();
            await _driver.WaitForFirstEgg();

            _driver.ClearStage();
            _trampoline = _driver.SpawnTrampoline(_config, start, end);

            // 게임에서처럼 Trampoline이 물리 세계에 놓인 뒤에 Egg가 닿게 함
            await UniTask.WaitForFixedUpdate();
        }

        private async UniTask LaunchAndWaitForBounce(Vector2 position, Vector2 velocity)
        {
            _driver.Launch(position, velocity);

            await _driver.WaitForBounce(_trampoline);
        }

        /// <summary>
        /// 튕긴 뒤 Egg가 출발한 쪽으로 MIN_BOUNCE_DISTANCE 이상 멀어지는지 확인합니다.
        /// </summary>
        private async UniTask AssertMovesAway(Vector2 start, Vector2 end, Vector2 origin)
        {
            float farthest = float.NegativeInfinity;
            float deadline = Time.time + WATCH_SECONDS;

            // Wall에 반사돼 돌아와도 결과가 바뀌지 않도록 가장 멀리 간 거리로 비교
            while (Time.time < deadline)
            {
                await UniTask.WaitForFixedUpdate();

                Vector2 position = _driver.ActiveEgg.transform.position;
                farthest = Mathf.Max(farthest, GetSignedDistance(start, end, position, origin));
            }

            Assert.Greater(farthest, MIN_BOUNCE_DISTANCE, $"The egg stayed on the trampoline. Farthest distance from the line: {farthest:F2}.");
        }
        #endregion
    }
}