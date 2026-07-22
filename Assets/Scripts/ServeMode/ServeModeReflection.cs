using System;
using System.Reflection;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 공용 리플렉션 유틸리티 — "기존 코드 무수정" 원칙에 따라
    /// 본편 클래스의 private 상태/메서드에 접근할 때 쓰는 헬퍼 모음 (DRY).
    /// 대상 이름이 바뀌면 MissingFieldException/MissingMethodException으로 명확히 실패한다.
    /// </summary>
    public static class ServeModeReflection
    {
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>private 필드 값을 읽는다.</summary>
        public static T GetField<T>(object target, string fieldName)
        {
            return (T)RequireField(target, fieldName).GetValue(target);
        }

        /// <summary>private 정적(static) 필드 값을 읽는다.</summary>
        public static T GetStaticField<T>(Type type, string fieldName)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null)
            {
                throw new MissingFieldException($"정적 필드를 찾지 못함: {type.Name}.{fieldName}");
            }
            return (T)field.GetValue(null);
        }

        /// <summary>private 필드에 값을 쓴다.</summary>
        public static void SetField(object target, string fieldName, object value)
        {
            RequireField(target, fieldName).SetValue(target, value);
        }

        /// <summary>자동 구현 프로퍼티(private set)의 백킹 필드에 값을 쓴다.</summary>
        public static void SetAutoProperty(object target, string propertyName, object value)
        {
            RequireField(target, $"<{propertyName}>k__BackingField").SetValue(target, value);
        }

        /// <summary>private 메서드를 호출하고 반환값을 돌려준다 (반환 없는 메서드는 null).</summary>
        public static object Invoke(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, PRIVATE_INSTANCE);
            if (method == null)
            {
                throw new MissingMethodException($"메서드를 찾지 못함: {target.GetType().Name}.{methodName}");
            }
            return method.Invoke(target, args != null && args.Length > 0 ? args : null);
        }

        /// <summary>필드형 이벤트(event Action)를 발행한다 — 구독자가 없으면 조용히 넘어간다.</summary>
        public static void RaiseEvent(object target, string eventName)
        {
            (RequireField(target, eventName).GetValue(target) as Action)?.Invoke();
        }

        private static FieldInfo RequireField(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, PRIVATE_INSTANCE);
            if (field == null)
            {
                throw new MissingFieldException($"필드를 찾지 못함: {target.GetType().Name}.{fieldName}");
            }
            return field;
        }
    }
}
