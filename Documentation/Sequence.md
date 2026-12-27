# Sequence

`PschLib.Scheduling.Sequence`로 동작을 시간순으로 배치하고 `TimerScheduler.ScheduleSequence`에 등록한다. 코어는 Unity에 의존하지 않는다. Unity에서는 `TimerSchedulerRunner`가 같은 API를 제공하고 매 프레임 시계를 진행한다.

## 기본 사용

```csharp
using System;
using PschLib.Scheduling;

var clock = new TimerScheduler();
var timeline = new Sequence()
    .Append(() => Console.WriteLine("시작"))
    .Delay(2f)
    .Append(() => Console.WriteLine("2초"))
    .Delay(3f)
    .Append(() => Console.WriteLine("5초"))
    .Insert(3f, () => Console.WriteLine("3초"))
    .Delay(1f);

TimerHandle run = clock.ScheduleSequence(timeline, () => Console.WriteLine("완료"));
clock.Tick(0f, 0f);          // 시작
clock.Tick(5f, 5f);          // 2초, 3초, 5초
run.Pause();
clock.Tick(1f, 1f);          // 일시정지 중
run.Resume();
clock.Tick(1f, 1f);          // 6초에 완료
```

| 호출 | 동작 |
| --- | --- |
| `Append(callback)` | 현재 끝 시각에 동작을 추가한다. 연달아 추가하면 같은 시각에 등록 순서대로 실행한다. |
| `Delay(seconds)` | 끝 시각을 초 단위로 늘린다. 마지막 동작 뒤에도 대기 시간을 둘 수 있다. |
| `Insert(atSeconds, callback)` | 처음부터의 절대 시각을 지정한다. 기존 끝보다 늦을 때만 길이가 늘어난다. |
| `AppendSequence(other)` | 현재 끝부터 다른 시퀀스의 동작과 마지막 대기를 복사한다. |
| `Count`, `Duration` | 등록한 동작 수와 총 길이(초)를 조회한다. |

## Unity에서 사운드와 연결

기본 컴포넌트는 `PschLib.Unity.Runtime`에 있다. 아래 예제에는 `PschLib.Runtime`, `PschLib.Unity.Runtime`, `PschLib.Unity.Audio`가 필요하다. 초기화된 [SoundManager](SoundManager.md)와 러너를 연결한다.

```csharp
using PschLib.Scheduling;
using PschLib.Unity.Audio;
using PschLib.Unity.Scheduling;
using UnityEngine;

public sealed class PreviewSequence : MonoBehaviour
{
    [SerializeField] private TimerSchedulerRunner runner;
    [SerializeField] private SoundManager sound;
    [SerializeField] private AudioClip cue;

    private TimerHandle run;
    private SoundHandle playing;

    public void Preview()
    {
        StopPreview();
        var sequence = new Sequence()
            .Append(() => sound.FadeGroup("Ambient", 0.2f, 1f))
            .Delay(1f)
            .Append(() => playing = sound.Play(cue, "UI"))
            .Delay(2f)
            .Append(() => sound.FadeGroup("Ambient", 1f, 1f))
            .Delay(1f);
        run = runner.ScheduleSequence(sequence, timeMode: TimerTimeMode.Unscaled);
    }

    private void OnDisable() => StopPreview();

    private void StopPreview()
    {
        if (run == null) return;
        run.Cancel();
        playing.Stop();
        if (sound && sound.IsInitialized)
            sound.FadeGroup("Ambient", 1f, 0f);
        run = null;
    }
}
```

## 실행 규칙

- 등록 한 건은 스케줄러 항목 하나와 `TimerHandle` 하나를 사용한다. 같은 정의로 여러 번 실행해도 각 실행의 진행 시간과 일시정지 상태는 독립적이다. 등록 후 정의를 수정하면 다음 실행부터 반영된다. 콜백이 캡처한 객체는 공유된다.
- 첫 동작이 0초라면 다음 활성 `Tick`에서 실행된다. 빈 시퀀스도 같은 방식으로 완료된다. 기본 시계는 `Scaled`다. 게임 정지 중에도 시간을 진행하려면 `Unscaled`를 지정한다.
- 한 번의 `Tick`이 여러 시점을 지나면 그 안에 도달한 동작을 시각순으로 모두 호출한다. 콜백 중 새로 등록한 타이머와 시퀀스는 다음 `Tick`부터 실행한다.
- 콜백 안에서 `Pause()`를 호출하면 해당 동작의 시각에서 멈춘다. 그 프레임의 남은 시간은 버린다. `Resume()` 후 다음 틱에 같은 시각의 나머지 동작부터 이어진다.
- 콜백은 동기식이다. 재생이나 페이드를 시작한 뒤 다음 동작까지 기다리려면 `Delay`로 간격을 지정한다. `Cancel()`, `Clear()`, 러너 파괴는 이후 동작과 완료 콜백을 취소한다. 이미 시작한 소리나 변경한 화면은 소유자가 직접 정리한다.
- 동작이 예외를 던지면 해당 실행을 취소한다. 스케줄러는 다른 항목까지 처리한 뒤 예외를 전파하고 Unity 러너는 이를 로그에 남긴다. 정상 완료 시 `onComplete`는 핸들이 완료 상태가 된 뒤 한 번만 호출된다.
