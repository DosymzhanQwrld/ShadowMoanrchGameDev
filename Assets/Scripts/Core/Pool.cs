using System;
using System.Collections.Generic;
using UnityEngine;

/// Простой пул компонентов: вместо new GameObject + Destroy объект выключается и кладётся в стек,
/// а при следующем запросе включается обратно. Убирает аллокации и паузы сборщика мусора (GC)
/// во время боя, где каждый удар порождает 2–3 системы частиц и вспышку света.
public sealed class ComponentPool<T> where T : Component
{
    readonly Stack<T> free = new();
    readonly Func<T> create;
    readonly Transform root;

    /// Сколько объектов реально создано (new GameObject) и сколько раз взяли готовый из пула.
    public int Created { get; private set; }
    public int Reused { get; private set; }
    public int Free => free.Count;
    public int InUse { get; private set; }

    public ComponentPool(Transform root, Func<T> create)
    {
        this.root = root;
        this.create = create;
    }

    public T Get()
    {
        while (free.Count > 0)
        {
            var x = free.Pop();
            if (!x) continue;               // объект мог быть уничтожен вместе со сценой
            x.gameObject.SetActive(true);
            Reused++; InUse++;
            return x;
        }
        Created++; InUse++;
        return create();
    }

    public void Release(T x)
    {
        if (!x) return;
        InUse = Mathf.Max(0, InUse - 1);
        if (!Perf.Pooling) { UnityEngine.Object.Destroy(x.gameObject); return; }
        x.gameObject.SetActive(false);
        x.transform.SetParent(root, false);
        free.Push(x);
    }
}

/// Отложенный возврат в пул без корутин и без аллокаций: FX каждый кадр проверяет этот список.
public sealed class DelayedReleases<T> where T : Component
{
    struct Item { public T obj; public float at; }
    readonly List<Item> items = new();
    readonly ComponentPool<T> pool;

    public DelayedReleases(ComponentPool<T> pool) { this.pool = pool; }

    public void Add(T obj, float delay) => items.Add(new Item { obj = obj, at = Time.time + delay });

    public void Tick()
    {
        float now = Time.time;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].at > now) continue;
            pool.Release(items[i].obj);
            items[i] = items[^1];
            items.RemoveAt(items.Count - 1);
        }
    }
}
