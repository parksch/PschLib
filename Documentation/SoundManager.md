# SoundManager

`PschLib.Unity.Audio`의 `SoundManager`는 Unity의 `AudioSource`를 재사용하는 재생 관리자다. Unity 메인 스레드에서 사용한다. 씬에 활성화된 `AudioListener`가 하나 있어야 한다. 매니저는 리스너와 오디오 에셋의 수명을 관리하지 않는다.

Unity의 `com.unity.modules.audio`가 설치된 프로젝트에서 활성화된다. 자체 asmdef를 사용한다면 `PschLib.Unity.Audio`를 참조한다. `ManagerGroup`을 직접 사용하는 어셈블리에는 `PschLib.Runtime` 참조도 추가한다.

## 시작과 종료

게임의 부트스트랩 오브젝트에 `SoundManager`를 추가하고 컴포넌트 참조를 연결한다. 다른 매니저와 함께 쓸 때는 소리를 사용하는 매니저보다 앞에 등록한다.

```csharp
using PschLib.Management;
using PschLib.Unity.Audio;
using UnityEngine;

public sealed class AudioExample : MonoBehaviour
{
    [SerializeField] private SoundManager sound;
    [SerializeField] private AudioClip roomTone;
    [SerializeField] private AudioClip click;
    private ManagerGroup managers;
    private SoundHandle ambience;

    private void Awake()
    {
        managers = new ManagerGroup(sound);
        managers.Initialize();
        sound.SetGroupVolume("Ambient", 0.7f);
        ambience = sound.Play(roomTone, "Ambient", loop: true, fadeInSeconds: 1f);
    }

    public void OnClick() => sound.Play(click, "UI", volume: 0.5f);

    public void SetFocus(bool focused) =>
        sound.FadeGroup("Ambient", focused ? 0.2f : 1f, 0.4f);

    public void EndAmbience() => ambience.Stop(0.5f);

    private void OnDestroy() => managers?.Shutdown();
}
```

단독 사용 시에는 `Initialize()` 또는 `Initialize(maxVoices)`로 시작하고 `Shutdown()`으로 정리한다. 초기화 전 재생과 중복 초기화는 예외를 발생시킨다. 씬을 넘어 재생하려면 소유 오브젝트의 수명을 게임에서 관리한다.

## 재생 규칙

- 그룹 이름은 대소문자를 구분한다. 기본값은 `Default`다. 그룹은 처음 사용할 때 생기고 종료할 때 해제되므로 고정된 이름을 사용한다.
- 개별 소리의 음량, 그룹 음량, 그룹 페이드 배율, 마스터 음량을 곱한다. 각 값은 0~1이다. `FadeGroup`을 1로 되돌리면 사용자가 변경한 최신 그룹 음량이 적용된다. 음소거는 재생 위치를 유지한 채 소리만 끈다.
- `SetGroupOutput`으로 그룹을 Unity의 `AudioMixerGroup`에 연결한다. 기본 출력으로 복원하려면 `null`을 전달한다.
- 기본은 2D 재생이다. `pan`은 -1~1, `pitch`는 0 초과 3 이하다. `position`을 전달하면 재생 시작 시 해당 월드 좌표에 3D 소스를 둔다. 소스는 매니저의 자식이므로 매니저를 이동하면 함께 움직인다.
- `SoundHandle`은 재생 한 건을 가리킨다. `Pause()`, `Resume()`, `FadeTo(volume, seconds)`, `Stop(fadeOutSeconds)`을 제공한다. `FadeTo(0, seconds)`는 무음으로 재생을 계속한다. 소스까지 반환하려면 `Stop`을 사용한다.
- `SetGroupPaused`는 이후 시작하는 소리에도 적용한다. 그룹 재개 시 직접 일시정지한 소리는 계속 멈춰 있다. 페이드는 `Time.timeScale`과 독립적으로 진행하며 일시정지된 재생은 페이드도 멈춘다. 정지 명령을 일시정지 중에 내리면 즉시 반환한다.
- `Voice Limit` 기본값은 32다. 소스는 필요할 때 만든다. 한도에 도달하거나 컴포넌트가 비활성화되어 있으면 새 재생은 `IsValid == false`인 핸들을 반환한다. 일시정지와 페이드 아웃 중에도 한 자리를 사용한다.
- 자연 종료는 다음 업데이트에서 회수한다. 핸들은 회수 이후 다른 재생을 조작하지 못한다. 컴포넌트를 비활성화하면 모든 재생을 정지하며 다시 활성화해도 이전 재생은 자동 재개되지 않는다.
- 클립의 로드와 해제는 호출자가 담당한다. Addressables 등에서 가져온 클립은 사용 중인 재생이 모두 종료된 뒤 해제한다. 개별 소스는 매니저가 소유하므로 외부에서 직접 수정하지 않는다.

## 검증

Unity Test Runner의 PlayMode에서 `PschLib.Tests.Audio.SoundManagerTests`를 실행한다. 테스트용 무음 클립을 메모리에 생성하고 정리한다.
