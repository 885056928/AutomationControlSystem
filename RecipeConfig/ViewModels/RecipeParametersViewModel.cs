using System.Collections.ObjectModel;
using System.Windows.Input;
using Common.Mvvm;
using Common.Services;
using Language.Services;
using RecipeConfig.Models;
using RecipeConfig.Services;

namespace RecipeConfig.ViewModels;

public sealed class RecipeParametersViewModel : ObservableObject, IDisposable
{
    public RecipeParametersViewModel(RecipeConfigService configService, IUserService? users = null)
    {
        _users = users;
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        RefreshCommand = new RelayCommand(
            ExecuteRefresh);
        SaveCommand = new RelayCommand(
            ExecuteSave,
            CanExecuteSave);
        CancelCommand = new RelayCommand(
            ExecuteCancel);
        LoadRecipes();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly RecipeConfigService _configService;
    private readonly IUserService? _users;
    private RecipeDefinition? _selectedRecipe;
    private string? _statusKey;
    // 草稿修改仅在保存成功后发布到运行参数，取消时可直接丢弃。
    private RecipeConfiguration? _draft;
    public event Action<bool>? CloseRequested;

    public ObservableCollection<RecipeDefinition> Recipes { get; } = [];

    public RecipeDefinition? SelectedRecipe
    {
        get => _selectedRecipe;
        set
        {
            if (SetProperty(ref _selectedRecipe, value)) OnPropertyChanged(nameof(HasSelectedRecipe));
        }
    }
    public bool HasSelectedRecipe => SelectedRecipe is not null;

    public string ConfigPath => _configService.ConfigPath;

    public string StatusMessage => _statusKey is null
        ? $"{LanguageManager.GetString("Parameter_RecipeCount")}: {Recipes.Count}"
        : LanguageManager.GetString(_statusKey);

    #endregion

    #region 命令

    public ICommand RefreshCommand { get; }
    public RelayCommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    #endregion

    #region 方法

    /// <summary>重新加载已保存的配方，替换当前编辑草稿。</summary>
    private void ExecuteRefresh(object? parameter) => LoadRecipes();

    /// <summary>仅在草稿包含配方且具备编辑权限时允许保存。</summary>
    private bool CanExecuteSave(object? parameter)
    {
        return _draft is not null && Recipes.Count > 0 && (_users is null || _users.HasPermission("RecipeParameters"));
    }

    /// <summary>通知窗口取消编辑并关闭，不保存当前配方草稿。</summary>
    private void ExecuteCancel(object? parameter) => CloseRequested?.Invoke(false);

    /// <summary>核对配方编辑权限及各配方必填信息，保存草稿成功后通知窗口确认关闭。</summary>
    private void ExecuteSave(object? parameter)
    {
        if (_users is not null && !_users.HasPermission("RecipeParameters"))
        {
            _statusKey = "Permission_Denied";
            OnPropertyChanged(nameof(StatusMessage));
            return;
        }
        if (_draft is null || Recipes.Count == 0) return;
        if (Recipes.Any(recipe => string.IsNullOrWhiteSpace(recipe.Name) ||
            string.IsNullOrWhiteSpace(recipe.Code) || string.IsNullOrWhiteSpace(recipe.Version)))
        {
            _statusKey = "Parameter_RecipeRequired";
            OnPropertyChanged(nameof(StatusMessage));
            return;
        }
        try
        {
            _configService.Save(_draft);
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            _statusKey = "Parameter_SaveFailed";
            OnPropertyChanged(nameof(StatusMessage));
            return;
        }
        CloseRequested?.Invoke(true);
    }

    /// <summary>刷新查看权限并加载配方草稿，优先恢复原选中配方，读取失败时更新状态。</summary>
    private void LoadRecipes()
    {
        var selectedId = SelectedRecipe?.Id;
        _draft = null;
        Recipes.Clear();
        SaveCommand.RaiseCanExecuteChanged();
        SelectedRecipe = null;
        _statusKey = null;
        _users?.RefreshAccess();
        if (_users is not null && !_users.HasPermission("RecipeParametersView"))
        {
            _statusKey = "Permission_Denied";
            OnPropertyChanged(nameof(StatusMessage));
            return;
        }
        try
        {
            _draft = _configService.Load();
            foreach (var recipe in _draft.Recipes) Recipes.Add(recipe);
            SaveCommand.RaiseCanExecuteChanged();
            SelectedRecipe = Recipes.FirstOrDefault(recipe => recipe.Id == selectedId) ?? Recipes.FirstOrDefault();
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            _statusKey = "Parameter_LoadFailed";
        }
        OnPropertyChanged(nameof(StatusMessage));
    }

    /// <summary>语言切换后更新配方数量或操作结果的状态提示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args) => OnPropertyChanged(nameof(StatusMessage));
    /// <summary>解除语言变化订阅，结束配方参数页面的通知监听。</summary>
    public void Dispose() => LanguageManager.LanguageChanged -= OnLanguageChanged;

    #endregion
}
