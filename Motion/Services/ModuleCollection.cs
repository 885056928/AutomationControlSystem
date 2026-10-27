using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Motion.Abstractions;
using Motion.MainModules;
using Motion.SubModules;

namespace Motion.Services;

/// <summary>持有全部业务模块，通过区分大小写的类名查找，并负责集合中模块的异步释放。</summary>
/// <remarks>构造仅创建模块实例，不启动线程；同一集合中的查找始终返回同一个实例。</remarks>
public sealed class ModuleCollection : IReadOnlyDictionary<string, ModuleBase>, IAsyncDisposable
{
    public ModuleCollection()
    {
        _modules = new ModuleBase[]
        {
            new MainModule(),
            new AlignerChipModule(),
            new BraidModule(),
            new ClearModule(),
            new CutBraidModule(),
            new DebugModule(),
            new DropChipModule(),
            new FTMeasureHigh(),
            new FTNozzleCheck(),
            new FlipperModule(),
            new FlipperToMainModule(),
            new IDBModule(),
            new LoadBraid(),
            new MTMeasureHigh(),
            new MTNozzleCheck(),
            new MainToFlipperModule(),
            new MainTowerModule(),
            new MonitorModule(),
            new PDBModule(),
            new PickChipModule(),
            new SD5SModule(),
            new SDBModule(),
            new SealingFilm(),
            new UnLoadBraid(),
            new WaferLoadUnLoad(),
        }.ToDictionary(module => module.Name, StringComparer.Ordinal);
    }

    private readonly Dictionary<string, ModuleBase> _modules;

    /// <summary>已注册的模块数量。</summary>
    public int Count => _modules.Count;

    /// <summary>全部模块名称，值与 ModuleNames 中的常量一致。</summary>
    public IEnumerable<string> Keys => _modules.Keys;

    /// <summary>集合持有的全部模块实例。</summary>
    public IEnumerable<ModuleBase> Values => _modules.Values;

    /// <summary>按名称获取模块；未知名称抛出 KeyNotFoundException，空引用抛出 ArgumentNullException。</summary>
    public ModuleBase this[string name] => _modules[name];

    /// <summary>判断是否存在指定名称的模块，名称区分大小写。</summary>
    public bool ContainsKey(string name) => _modules.ContainsKey(name);

    /// <summary>尝试查找模块；未找到时返回 false，module 为 null。</summary>
    public bool TryGetValue(string name, [MaybeNullWhen(false)] out ModuleBase module)
    {
        return _modules.TryGetValue(name, out module);
    }

    /// <summary>遍历模块名称及对应实例。</summary>
    public IEnumerator<KeyValuePair<string, ModuleBase>> GetEnumerator() => _modules.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>逐个等待模块退出并释放；某个模块失败时仍尝试释放其余模块，最后汇总异常。</summary>
    /// <remarks>退出超时不强杀线程，调用方可再次 await DisposeAsync 重试释放。</remarks>
    public async ValueTask DisposeAsync()
    {
        List<Exception>? errors = null;
        foreach (var module in _modules.Values)
        {
            try
            {
                await module.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                // 每个模块独立持有线程，一个模块退出失败不能阻止其他模块回收资源。
                errors ??= new List<Exception>();
                errors.Add(new InvalidOperationException($"模块 {module.Name} 释放失败。", error));
            }
        }

        if (errors is not null)
        {
            throw new AggregateException("模块集合释放失败，请检查各模块退出情况。", errors);
        }
    }
}
