using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 바닥 오염(물/소스) 마커 컴포넌트.
    /// 활성 오염을 정적 레지스트리로 관리해, 청소 시스템이 매 프레임
    /// FindObjectsByType을 호출하지 않고 O(n) 목록 순회만으로 대상을 찾게 한다.
    /// </summary>
    public class Contamination : MonoBehaviour
    {
        private static readonly List<Contamination> _active = new List<Contamination>();

        /// <summary>현재 씬에 살아 있는 오염 목록 (읽기 전용).</summary>
        public static IReadOnlyList<Contamination> Active => _active;

        private void OnEnable()
        {
            _active.Add(this);
        }

        private void OnDisable()
        {
            _active.Remove(this);
        }
    }
}
