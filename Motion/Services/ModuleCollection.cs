using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Motion.Abstractions;
using Motion.MainModules;
using Motion.SubModules;

namespace Motion.Services;

/// <summary>持有业务模块，通过区分大小写的类名查找，并负责集合中模块的异步释放。</summary>
/// <remarks>构造仅创建模块实例，不启动线程；同一集合中的查找始终返回同一个实例。</remarks>
public sealed class ModuleCollection : IReadOnlyDictionary<string, ModuleBase>, IAsyncDisposable
{
    public ModuleCollection()
        : this(new ModuleBase[]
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
        })
    {
    }

    /// <summary>使用指定实例创建集合，允许传入空集合，由主模块初始化时补齐一级模块。</summary>
    /// <remarks>成功构造后，传入实例的释放由集合负责；同名模块不允许重复注册。</remarks>
    public ModuleCollection(IEnumerable<ModuleBase> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        _modules = new Dictionary<string, ModuleBase>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            ArgumentNullException.ThrowIfNull(module);
            _modules.Add(module.Name, module);
        }
    }

    private readonly Dictionary<string, ModuleBase> _modules;
    private readonly object _gate = new();
    private bool _isDisposing;

    /// <summary>已注册的模块数量。</summary>
    public int Count
    {
        get
        {
            lock (_gate) return _modules.Count;
        }
    }

    /// <summary>全部模块名称，值与 ModuleNames 中的常量一致。</summary>
    public IEnumerable<string> Keys
    {
        get
        {
            lock (_gate) return _modules.Keys.ToArray();
        }
    }

    /// <summary>集合持有的全部模块实例。</summary>
    public IEnumerable<ModuleBase> Values
    {
        get
        {
            lock (_gate) return _modules.Values.ToArray();
        }
    }

    /// <summary>按名称获取模块；未知名称抛出 KeyNotFoundException，空引用抛出 ArgumentNullException。</summary>
    public ModuleBase this[string name]
    {
        get
        {
            lock (_gate) return _modules[name];
        }
    }

    /// <summary>判断是否存在指定名称的模块，名称区分大小写。</summary>
    public bool ContainsKey(string name)
    {
        lock (_gate) return _modules.ContainsKey(name);
    }

    /// <summary>尝试查找模块；未找到时返回 false，module 为 null。</summary>
    public bool TryGetValue(string name, [MaybeNullWhen(false)] out ModuleBase module)
    {
        lock (_gate) return _modules.TryGetValue(name, out module);
    }

    /// <summary>遍历模块名称及对应实例。</summary>
    public IEnumerator<KeyValuePair<string, ModuleBase>> GetEnumerator()
    {
        // 初始化可能正在补齐模块，遍历快照以免枚举器因新增项失效。
        lock (_gate) return ((IEnumerable<KeyValuePair<string, ModuleBase>>)_modules.ToArray()).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>初始化时按名称补齐模块，重复初始化复用实例，释放开始后禁止新增。</summary>
    internal TModule AddIfMissing<TModule>(string name) where TModule : ModuleBase, new()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposing, this);
            if (_modules.TryGetValue(name, out var existing))
            {
                return existing as TModule ?? throw new InvalidOperationException($"模块 {name} 的已注册类型与 {typeof(TModule).Name} 不一致。");
            }
            var module = new TModule();
            _modules.Add(name, module);
            return module;
        }
    }

    /// <summary>向模块私有集合登记公共集合中的同一个实例；同名的不同实例明确拒绝。</summary>
    internal void AddReference(ModuleBase module)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isDisposing, this);
            if (_modules.TryGetValue(module.Name, out var existing))
            {
                if (!ReferenceEquals(existing, module))
                {
                    throw new InvalidOperationException($"私有集合中的模块 {module.Name} 与公共集合不是同一个实例。");
                }
                return;
            }
            _modules.Add(module.Name, module);
        }
    }

    /// <summary>逐个等待模块退出并释放；某个模块失败时仍尝试释放其余模块，最后汇总异常。</summary>
    /// <remarks>退出超时不强杀线程，调用方可再次 await DisposeAsync 重试释放。</remarks>
    public async ValueTask DisposeAsync()
    {
        lock (_gate) _isDisposing = true;
        List<Exception>? errors = null;
        foreach (var module in Values)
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
