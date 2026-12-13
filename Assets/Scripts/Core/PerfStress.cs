using Unity.Profiling;
using UnityEngine;

/// Стресс-тест эффектов для замера Profiler "до / после" пулинга.
/// Добавляется на любой объект в Play Mode: каждый кадр создаёт удары (частицы), вспышки и декали,
/// как в большом бою, и через ProfilerRecorder считает время кадра и мусор (GC Alloc) за кадр.
/// Итог пишется в Console, например: "[PerfStress] pooling=ON  frames=600  cpu=6.1 ms  gc=0.4 KB/frame".
public class PerfStress : MonoBehaviour
{
    public int hitsPerFrame = 6;
    public int frames = 600;
    public bool pauseProfilerAtEnd = true;

    ProfilerRecorder gcRec, mainRec;
    int done;
    double gcSum, cpuSum;

    void OnEnable()
    {
        gcRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
        done = 0; gcSum = cpuSum = 0;
    }

    void OnDisable() { gcRec.Dispose(); mainRec.Dispose(); }

    void Update()
    {
        Vector3 c = transform.position;
        for (int i = 0; i < hitsPerFrame; i++)
        {
            Vector3 p = c + new Vector3(Random.Range(-8f, 8f), 1f, Random.Range(-8f, 8f));
            FX.HitSpark(p, new Color(1f, 0.4f, 0.2f));
        }
        if (done % 4 == 0) FX.Flash(c + Vector3.up * 2f, Color.cyan, 4f, 6f, 0.2f);
        if (done % 10 == 0) FX.Shockwave(c, 4f, new Color(0.6f, 0.4f, 1f));

        if (done > 30) // первые кадры пропускаем: пул ещё наполняется
        {
            gcSum += gcRec.LastValue;
            cpuSum += mainRec.LastValue * 1e-6; // нс -> мс
        }
        if (++done < frames) return;
        int n = frames - 31;
#if UNITY_EDITOR
        // останавливаем запись Profiler, чтобы кадры теста остались в окне для скриншота
        if (pauseProfilerAtEnd) UnityEditorInternal.ProfilerDriver.enabled = false;
#endif
        Debug.Log($"[PerfStress] pooling={(Perf.Pooling ? "ON" : "OFF")}  frames={n}  cpu={cpuSum / n:F2} ms  gc={gcSum / n / 1024.0:F2} KB/frame  poolCreated={FX.PoolCreated} poolReused={FX.PoolReused}");
        Destroy(this);
    }
}
