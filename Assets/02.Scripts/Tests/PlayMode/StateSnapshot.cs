using System;
using System.Collections.Generic;

namespace CodeJelly.BounceOrBreak.Tests.PlayMode
{
    /// <summary>
    /// 한 시점의 상태를 경로와 값으로 담는 클래스.
    /// </summary>
    internal sealed class StateSnapshot
    {
        #region Private Variables
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
        #endregion


        #region Public Methods
        /// <summary>
        /// 경로에 값을 기록합니다.
        /// </summary>
        public void Add(string path, string value)
        {
            _values[path] = value;
        }

        /// <summary>
        /// 기대하는 상태와 다른 항목을 한 줄씩 반환합니다. 같으면 빈 문자열입니다.
        /// </summary>
        public string GetDifference(StateSnapshot expected)
        {
            SortedSet<string> keys = new SortedSet<string>(expected._values.Keys, StringComparer.Ordinal);
            keys.UnionWith(_values.Keys);

            List<string> differences = new List<string>();

            foreach (string key in keys)
            {
                if (expected.GetValue(key) != GetValue(key))
                {
                    differences.Add($"{key}: expected {expected.GetValue(key)}, actual {GetValue(key)}");
                }
            }

            return string.Join("\n", differences);
        }
        #endregion


        #region Private Methods
        private string GetValue(string key)
        {
            return _values.TryGetValue(key, out string value) ? value : "(none)";
        }
        #endregion
    }
}