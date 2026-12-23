using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Styling;
using AvaloniaEdit.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Mercury.Editor.Localization;
using Mercury.Editor.Models.Messages;
using Mercury.Editor.Services;
using Mercury.Editor.Views;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.ViewModels;

public partial class PreferencesViewModel : BaseViewModel<PreferencesViewModel, PreferencesView>, INotifyDataErrorInfo {

    private readonly SettingsService settings;
    private readonly ThemeService themeService;
    
    public List<CultureInfo> AvailableLanguages { get; } = [..LocalizationManager.AvailableCultures];
    [ObservableProperty] private int selectedLanguageIndex;

    private readonly List<ThemeVariant> themeVariants = [];
    [ObservableProperty] private ObservableCollection<string> themeNames = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowLightModeWipMessage))] private int selectedThemeIndex;
    public bool ShowLightModeWipMessage => ThemeNames.Count > SelectedThemeIndex && ThemeNames[SelectedThemeIndex] == "Light";

    [ObservableProperty] private string onlineCheck = string.Empty;
    private string? onlineCheckError; 

    [ObservableProperty] private int configVersion;

    public PreferencesViewModel(SettingsService settingsService, ThemeService themeService) {
        settings = settingsService;
        this.themeService = themeService;
    }
    
    public void Load() {
        SelectedLanguageIndex = AvailableLanguages.IndexOf(LocalizationManager.CurrentCulture);
        ConfigVersion = settings.Preferences.ConfigVersion;
        OnlineCheck = settings.Preferences.OnlineCheckFrequency.ToString("g");
        
        themeVariants.AddRange(themeService.GetAvailableThemes());
        ThemeNames.AddRange(themeVariants.Select(x => (string)x.Key));
        int themeIdx = ThemeNames.IndexOf(settings.Preferences.Theme);
        if (themeIdx == -1) {
            // default dark mode
            themeIdx = themeVariants.FindIndex(x => ((string)x.Key) == "Dark");
        }
        SelectedThemeIndex = -1;
        SelectedThemeIndex = themeIdx;
    }
    
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task Apply() {
        
        if (!AvailableLanguages[SelectedLanguageIndex].Equals(LocalizationManager.CurrentCulture)) {
            Logger.LogInformation("Changing to culture: {culture}", AvailableLanguages[SelectedLanguageIndex]);
            LocalizationManager.CurrentCulture = AvailableLanguages[SelectedLanguageIndex];
            settings.Preferences.Language = LocalizationManager.CurrentCulture;
            // cheap hack para nao precisar localizar os itens da arvore de arquivos
            WeakReferenceMessenger.Default.Send<ProjectTreeInvalidationMessage>();
        }

        if (TimeSpan.TryParse(OnlineCheck, out TimeSpan check)) {
            settings.Preferences.OnlineCheckFrequency = check;
        }
        
        // seta o novo tema
        settings.Preferences.Theme = ThemeNames[SelectedThemeIndex];
        themeService.SetApplicationTheme(themeVariants[SelectedThemeIndex]);
        
        // se limpou, aqui efetiva
        await settings.SaveSettings();
        GetView()?.Close();
    }

    [RelayCommand]
    private void ClearRecentProjects() {
        settings.Preferences.RecentProjects.Clear();
    }

    private bool CanApply() {
        return !HasErrors;
    }

    partial void OnOnlineCheckChanged(string value) {
        bool result = TimeSpan.TryParse(value, out TimeSpan _);
        onlineCheckError = result ? null : PreferencesResources.OnlineCheckErrorValue;
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(OnlineCheck)));
    }

    public IEnumerable GetErrors(string? propertyName) {
        if (propertyName == nameof(OnlineCheck)) {
            return new[] { onlineCheckError };
        }

        return null!;
    }

    public bool HasErrors => onlineCheckError != null; 
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
}