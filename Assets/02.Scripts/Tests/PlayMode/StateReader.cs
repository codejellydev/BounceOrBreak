using CodeJelly.BounceOrBreak.Core.Pause;
using CodeJelly.BounceOrBreak.Game;
using CodeJelly.BounceOrBreak.Game.Gameplay.Egg;
using CodeJelly.BounceOrBreak.Game.Input;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CodeJelly.BounceOrBreak.Tests.PlayMode
{
    /// <summary>
    /// 씬과 객체의 상태를 리플렉션으로 읽어 StateSnapshot을 만드는 클래스.
    /// 새로 생긴 필드도 자동으로 비교 대상이 됩니다.
    /// </summary>
    internal sealed class StateReader
    {
        #region Private Variables
        private const string PROJECT_NAMESPACE = "CodeJelly.BounceOrBreak";
        private const BindingFlags FIELD_FLAGS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>
        /// Unity 컴포넌트에서 읽을 프로퍼티.
        /// </summary>
        private static readonly string[] COMPONENT_PROPERTIES =
        {
            "enabled", "isTrigger", "simulated", "constraints", "linearVelocity", "angularVelocity", "points",
            "sprite", "color", "sortingOrder", "positionCount", "alpha", "interactable", "blocksRaycasts", "text"
        };

        /// <summary>
        /// 비교하지 않을 필드. 실행마다 달라지거나 다음 사용 전에 새로 생성됨.
        /// </summary>
        private static readonly Dictionary<Type, string[]> EXCLUDED_FIELDS = new Dictionary<Type, string[]>
        {
            { typeof(PausableStopwatch), new string[] { "_startTime", "_pauseStartTime", "_totalPausedTime" } },
            { typeof(InputManager), new string[] { "_playerTouchPosition", "_uiTouchPosition" } },

            // 이전 Round의 Selector가 남지만 _selectorWave가 비워져 다음 스폰에서 새로 생성됨
            { typeof(EggSpawner), new string[] { "_selector" } }
        };

        /// <summary>
        /// 비활성 자식을 읽지 않을 루트. Pool에 쌓인 개수는 플레이에 따라 달라짐.
        /// </summary>
        private static readonly string[] POOL_ROOTS = { GameConstants.Egg.ROOT_NAME, GameConstants.Trampoline.ROOT_NAME };

        /// <summary>
        /// 읽지 않을 오브젝트. 게임오버 때마다 결과로 다시 채워지며, 그 전까지는 패널과 함께 숨겨져 있음.
        /// </summary>
        private static readonly string[] EXCLUDED_PATHS =
        {
            "GameOverPanelView[0]/Modal[0]/Body[0]/ScoreRow[0]/CurrentScoreText",
            "GameOverPanelView[0]/Modal[0]/Body[0]/BestRow[0]/BestScoreText",
            "GameOverPanelView[0]/Modal[0]/Body[0]/NewBestBadge"
        };

        /// <summary>
        /// 이미 읽은 객체. 순환 참조에서 무한 재귀를 방지.
        /// </summary>
        private readonly HashSet<object> _readObjects = new HashSet<object>();

        private StateSnapshot _snapshot;
        #endregion


        #region Public Methods
        /// <summary>
        /// 씬의 모든 오브젝트와 service에서 참조로 이어지는 객체의 상태를 읽습니다.
        /// </summary>
        public StateSnapshot Read(Scene scene, object service)
        {
            Clear();
            AddSiblings("Scene", scene.GetRootGameObjects(), false);
            AddObject(service.GetType().Name, service);

            return _snapshot;
        }

        /// <summary>
        /// target과 그 자식의 상태를 읽습니다.
        /// </summary>
        public StateSnapshot Read(GameObject target)
        {
            Clear();
            AddGameObject(target.name, target, false);

            return _snapshot;
        }
        #endregion


        #region Private Methods
        /// <summary>
        /// 값을 비교용 문자열로 변환합니다.
        /// </summary>
        /// <returns>문자열. 내부를 더 읽어야 하는 값이면 null</returns>
        private static string Format(object value)
        {
            switch (value)
            {
                case null:
                    return "null";

                case Object unityObject:
                    return (unityObject == null) ? "null" : $"{unityObject.GetType().Name} {unityObject.name}";

                case string text:
                    return $"\"{text}\"";

                case float number:
                    return number.ToString("F3", CultureInfo.InvariantCulture);

                case Vector2 vector:
                    return vector.ToString("F3");

                case Vector3 vector:
                    return vector.ToString("F3");

                case Quaternion rotation:
                    return rotation.eulerAngles.ToString("F3");

                case Delegate _:
                    return "delegate";
            }

            Type type = value.GetType();

            if (type.IsPrimitive == true || type.IsEnum == true || value is Color)
            {
                return value.ToString();
            }

            bool isNested = value is IEnumerable || IsProjectType(type) == true || GetCurrentValue(type) != null;

            return (isNested == true) ? null : type.Name;
        }

        private static bool IsProjectType(Type type)
        {
            return type.Namespace != null && type.Namespace.StartsWith(PROJECT_NAMESPACE, StringComparison.Ordinal);
        }

        private static bool IsExcludedPath(string path)
        {
            foreach (string excluded in EXCLUDED_PATHS)
            {
                if (path.EndsWith(excluded, StringComparison.Ordinal) == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsExcludedField(Type type, string name)
        {
            return EXCLUDED_FIELDS.TryGetValue(type, out string[] names) == true && 0 <= Array.IndexOf(names, name);
        }

        private static PropertyInfo GetCurrentValue(Type type)
        {
            return type.GetProperty("CurrentValue");
        }

        /// <summary>
        /// 이전에 읽은 내용을 비우고 새 StateSnapshot을 준비합니다.
        /// </summary>
        private void Clear()
        {
            _readObjects.Clear();
            _snapshot = new StateSnapshot();
        }

        /// <summary>
        /// 형제 오브젝트를 읽습니다. 이름이 같으면 순서로 구분합니다.
        /// </summary>
        private void AddSiblings(string path, IEnumerable<GameObject> siblings, bool skipInactive)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>();

            foreach (GameObject sibling in siblings)
            {
                string siblingPath = $"{path}/{sibling.name}";

                if (IsExcludedPath(siblingPath) == true || (skipInactive == true && sibling.activeSelf == false))
                {
                    continue;
                }

                counts.TryGetValue(sibling.name, out int index);
                counts[sibling.name] = index + 1;

                bool isPoolRoot = 0 <= Array.IndexOf(POOL_ROOTS, sibling.name);
                AddGameObject($"{siblingPath}[{index}]", sibling, isPoolRoot);
            }
        }

        private void AddGameObject(string path, GameObject target, bool skipInactiveChildren)
        {
            _snapshot.Add($"{path}.activeSelf", Format(target.activeSelf));
            _snapshot.Add($"{path}.localPosition", Format(target.transform.localPosition));
            _snapshot.Add($"{path}.localRotation", Format(target.transform.localRotation));
            _snapshot.Add($"{path}.localScale", Format(target.transform.localScale));

            foreach (Component component in target.GetComponents<Component>())
            {
                string componentPath = $"{path}.{component.GetType().Name}";

                foreach (string name in COMPONENT_PROPERTIES)
                {
                    PropertyInfo property = component.GetType().GetProperty(name);

                    if (property != null)
                    {
                        AddValue($"{componentPath}.{name}", property.GetValue(component));
                    }
                }

                if (IsProjectType(component.GetType()) == true)
                {
                    AddObject(componentPath, component);
                }
            }

            List<GameObject> children = new List<GameObject>();

            foreach (Transform child in target.transform)
            {
                children.Add(child.gameObject);
            }

            AddSiblings(path, children, skipInactiveChildren);
        }

        /// <summary>
        /// 객체의 필드를 프로젝트 타입인 부모 클래스까지 읽습니다.
        /// </summary>
        private void AddObject(string path, object target)
        {
            if (target.GetType().IsValueType == false && _readObjects.Add(target) == false)
            {
                return;
            }

            for (Type type = target.GetType(); type != null && IsProjectType(type) == true; type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(FIELD_FLAGS))
                {
                    if (IsExcludedField(type, field.Name) == false)
                    {
                        AddValue($"{path}.{field.Name}", field.GetValue(target));
                    }
                }
            }
        }

        private void AddValue(string path, object value)
        {
            string text = Format(value);

            if (text != null)
            {
                _snapshot.Add(path, text);

                return;
            }

            PropertyInfo currentValue = GetCurrentValue(value.GetType());

            if (currentValue != null)
            {
                AddValue(path, currentValue.GetValue(value));

                return;
            }

            if (value is IDictionary dictionary)
            {
                _snapshot.Add($"{path}.Count", Format(dictionary.Count));

                foreach (DictionaryEntry entry in dictionary)
                {
                    AddValue($"{path}[{entry.Key}]", entry.Value);
                }

                return;
            }

            if (value is IEnumerable items)
            {
                int index = 0;

                foreach (object item in items)
                {
                    AddValue($"{path}[{index}]", item);
                    index++;
                }

                _snapshot.Add($"{path}.Count", Format(index));

                return;
            }

            AddObject(path, value);
        }
        #endregion
    }
}