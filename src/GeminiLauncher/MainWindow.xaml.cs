using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using GeminiLauncher.Models;
using GeminiLauncher.Services;
using Microsoft.Win32;

namespace GeminiLauncher;

public partial class MainWindow : Window
{
    private readonly GeminiCliService _geminiService = new();
    private readonly SettingsStore _settingsStore = new();
    private readonly ThemeService _themeService;
    private LauncherSettings _settings = new();
    private GeminiReadiness _readiness = GeminiReadiness.Checking;
    private string? _selectedWorkspace;
    private Uri? _supportUri;
    private string? _settingsWarning;

    public MainWindow()
    {
        InitializeComponent();
        _themeService = new ThemeService(this);
        SourceInitialized += (_, _) => _themeService.Apply();
        Loaded += OnLoaded;
        Closed += (_, _) => _themeService.Dispose();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _themeService.Apply();
        _settings = await _settingsStore.LoadAsync();
        _settingsWarning = _settingsStore.LastLoadWarning;
        _supportUri = SupportConfiguration.Load(AppContext.BaseDirectory);
        SupportButton.Visibility = _supportUri is null ? Visibility.Collapsed : Visibility.Visible;
        RefreshRecentItems();
        await CheckGeminiAsync();
        await UiCapture.CaptureIfRequestedAsync(this);
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog
        {
            Title = "Choose a Gemini workspace",
            Multiselect = false,
        };

        if (_selectedWorkspace is not null)
        {
            picker.InitialDirectory = _selectedWorkspace;
        }

        if (picker.ShowDialog(this) == true)
        {
            SelectWorkspace(picker.FolderName);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximizeRestore();
            return;
        }

        DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e) => ToggleMaximizeRestore();

    private void Close_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void ToggleMaximizeRestore()
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private async void Launch_Click(object sender, RoutedEventArgs e) => await LaunchSelectedAsync();

    private async void LaunchRecent_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string workspace } && SelectWorkspace(workspace))
        {
            await LaunchSelectedAsync();
        }
    }

    private async void RemoveRecent_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string workspace })
        {
            return;
        }

        _settings.RecentWorkspaces = RecentWorkspaceService.Remove(_settings.RecentWorkspaces, workspace).ToList();
        await SaveSettingsAsync();
        RefreshRecentItems();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await CheckGeminiAsync();

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(DiagnosticsText.Text);
            StatusText.Text = "Diagnostics copied to the clipboard.";
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            ShowDiagnostics("The clipboard is unavailable", exception.Message);
        }
    }

    private void Support_Click(object sender, RoutedEventArgs e)
    {
        if (_supportUri is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(_supportUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ShowDiagnostics("IT support could not be opened", exception.Message);
        }
    }

    private bool SelectWorkspace(string path)
    {
        var validation = WorkspaceValidator.Validate(path);
        if (!validation.IsValid || validation.NormalizedPath is null)
        {
            _selectedWorkspace = null;
            WorkspacePathText.Text = "No folder selected";
            WorkspacePathText.ToolTip = validation.Message;
            ShowDiagnostics("Workspace not available", validation.Message);
            UpdateLaunchState();
            return false;
        }

        _selectedWorkspace = validation.NormalizedPath;
        WorkspacePathText.Text = validation.NormalizedPath;
        WorkspacePathText.ToolTip = validation.NormalizedPath;
        if (_readiness.IsReady && _settingsWarning is null)
        {
            HideDiagnostics();
        }

        UpdateLaunchState();
        return true;
    }

    private async Task CheckGeminiAsync()
    {
        _readiness = GeminiReadiness.Checking;
        StatusText.Text = _readiness.Status;
        StatusDot.Fill = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        RefreshButton.IsEnabled = false;
        UpdateLaunchState();

        try
        {
            _readiness = await _geminiService.CheckAsync();
            StatusText.Text = _readiness.Status;
            StatusDot.Fill = (Brush)Application.Current.Resources[
                _readiness.IsReady ? "SuccessBrush" : "ErrorBrush"];

            if (!_readiness.IsReady)
            {
                ShowDiagnostics(_readiness.Status, _readiness.Diagnostics);
            }
            else if (_settingsWarning is not null)
            {
                ShowDiagnostics("Settings were reset", _settingsWarning);
            }
            else
            {
                HideDiagnostics();
            }
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            UpdateLaunchState();
        }
    }

    private async Task LaunchSelectedAsync()
    {
        if (_selectedWorkspace is null || !_readiness.IsReady || _readiness.ExecutablePath is null)
        {
            return;
        }

        var validation = WorkspaceValidator.Validate(_selectedWorkspace);
        if (!validation.IsValid || validation.NormalizedPath is null)
        {
            SelectWorkspace(_selectedWorkspace);
            return;
        }

        try
        {
            WindowsProcessLauncher.Launch(_readiness.ExecutablePath, validation.NormalizedPath);
            _settings.RecentWorkspaces = RecentWorkspaceService
                .Add(_settings.RecentWorkspaces, validation.NormalizedPath)
                .ToList();
            await SaveSettingsAsync();
            RefreshRecentItems();
            StatusText.Text = $"Gemini launched in {validation.NormalizedPath}";
            HideDiagnostics();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            ShowDiagnostics(
                "Gemini could not be launched",
                $"Executable: {_readiness.ExecutablePath}\nWorkspace: {validation.NormalizedPath}\n{exception.GetType().Name}: {exception.Message}");
        }
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            await _settingsStore.SaveAsync(_settings);
            _settingsWarning = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _settingsWarning = $"Recent workspaces could not be saved: {exception.Message}";
            ShowDiagnostics("Settings could not be saved", _settingsWarning);
        }
    }

    private void RefreshRecentItems()
    {
        RecentItems.ItemsSource = null;
        RecentItems.ItemsSource = _settings.RecentWorkspaces;
        RecentEmptyText.Visibility = _settings.RecentWorkspaces.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateLaunchState() =>
        LaunchButton.IsEnabled = _readiness.IsReady && _selectedWorkspace is not null;

    private void ShowDiagnostics(string title, string details)
    {
        DiagnosticsText.Text = $"{title}\n\n{details}";
        DiagnosticsPanel.Visibility = Visibility.Visible;
        StatusText.Text = title;
        StatusDot.Fill = (Brush)Application.Current.Resources["ErrorBrush"];
    }

    private void HideDiagnostics()
    {
        DiagnosticsPanel.Visibility = Visibility.Collapsed;
        DiagnosticsText.Text = string.Empty;
    }
}
