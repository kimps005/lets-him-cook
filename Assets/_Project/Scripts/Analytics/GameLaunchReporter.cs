using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Analytics
{
    /// <summary>
    /// 게임 실행 시 웹 트래킹 서버로 "실행 로그"를 1회 전송하는 리포터.
    ///
    /// 광고 성과 측정의 마지막 조각이다. 웹(홍보 페이지)과 게임은 서로 다른 프로그램이라
    /// 쿠키로 이을 수 없으므로, 서버가 "이 IP가 최근 72시간 안에 마지막으로 클릭한 광고"를
    /// 찾아 유입 경로를 추정한다(last-touch attribution). 게임은 실행 사실만 알려주면 된다.
    ///
    /// 설계 원칙:
    /// - 씬·프리팹에 아무것도 배치하지 않는다. [RuntimeInitializeOnLoadMethod]로 자동 기동하므로
    ///   기존 씬 파일을 건드리지 않아 팀원 작업과 충돌하지 않는다.
    /// - 전송 실패는 조용히 무시한다. 트래킹 때문에 게임 플레이가 막히면 안 된다.
    /// - 에디터에서는 전송하지 않는다(개발 중 테스트 실행이 통계를 오염시키지 않도록).
    /// </summary>
    public static class GameLaunchReporter
    {
        /// <summary>트래킹 수집 엔드포인트.</summary>
        private const string ENDPOINT = "https://mechu-web.vercel.app/api/track";

        /// <summary>
        /// 플랫폼 구분자. 스팀 출시 후 Steamworks를 도입하면 "steam"으로 바꾸고
        /// 아래 ResolveUserId()가 실제 Steam ID를 반환하도록 교체한다.
        /// </summary>
        private const string PLATFORM_TYPE = "standalone";

        /// <summary>설치 단위 익명 ID를 보관하는 PlayerPrefs 키.</summary>
        private const string USER_ID_KEY = "mechu.launch.user_id";

        /// <summary>응답을 기다리는 최대 시간(초). 서버가 느려도 게임 진행을 붙잡지 않는다.</summary>
        private const int TIMEOUT_SEC = 5;

        /// <summary>
        /// 첫 씬이 로드된 뒤 자동 호출된다(엔진이 직접 호출하므로 별도 배치가 필요 없다).
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ReportOnLaunch()
        {
#if UNITY_EDITOR
            // 에디터 플레이 모드는 집계 대상이 아니다.
            return;
#else
            // 코루틴 실행에는 MonoBehaviour가 필요하다. 화면·하이라키에 보이지 않는
            // 임시 오브젝트를 만들어 전송이 끝나면 스스로 파괴한다.
            GameObject host = new GameObject("[GameLaunchReporter]")
            {
                hideFlags = HideFlags.HideInHierarchy
            };
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<LaunchReportRunner>().Begin(BuildPayload());
#endif
        }

        /// <summary>
        /// 서버로 보낼 JSON 본문을 만든다.
        /// 값에 따옴표·역슬래시가 섞일 수 없는 형태(플랫폼 상수, GUID)만 넣으므로
        /// 별도 이스케이프 없이 안전하다.
        /// </summary>
        private static string BuildPayload()
        {
            return "{\"type\":\"game_launch\",\"platformType\":\"" + PLATFORM_TYPE +
                   "\",\"userId\":\"" + ResolveUserId() + "\"}";
        }

        /// <summary>
        /// 이 설치본을 식별할 익명 ID를 반환한다(최초 1회 발급 후 재사용).
        ///
        /// 기기 지문(deviceUniqueIdentifier) 대신 자체 발급 GUID를 쓰는 이유:
        /// 기기 정보를 수집하지 않으면서도 "같은 사람의 반복 실행"을 한 번만 세는 목적을
        /// 동일하게 달성할 수 있기 때문이다(개인정보 최소 수집).
        ///
        /// TODO(스팀 출시): Steamworks 도입 후 SteamUser.GetSteamID()로 교체.
        /// </summary>
        private static string ResolveUserId()
        {
            string saved = PlayerPrefs.GetString(USER_ID_KEY, string.Empty);
            if (!string.IsNullOrEmpty(saved))
            {
                return saved;
            }

            string issued = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(USER_ID_KEY, issued);
            PlayerPrefs.Save();
            return issued;
        }

        /// <summary>
        /// 실제 전송을 담당하는 내부 러너. 외부에서 쓸 일이 없어 중첩 클래스로 감춘다.
        /// </summary>
        private sealed class LaunchReportRunner : MonoBehaviour
        {
            /// <summary>전송을 시작한다.</summary>
            public void Begin(string payload)
            {
                StartCoroutine(SendRoutine(payload));
            }

            private IEnumerator SendRoutine(string payload)
            {
                using (UnityWebRequest request = new UnityWebRequest(ENDPOINT, UnityWebRequest.kHttpVerbPOST))
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.timeout = TIMEOUT_SEC;

                    yield return request.SendWebRequest();

                    // 실패해도 재시도하지 않는다. 실행 로그 한 건이 빠지는 것보다
                    // 게임이 네트워크에 발목 잡히지 않는 편이 중요하다.
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.Log($"[GameLaunchReporter] 실행 로그 전송 실패(무시): {request.error}");
                    }
                }

                Destroy(gameObject);
            }
        }
    }
}
