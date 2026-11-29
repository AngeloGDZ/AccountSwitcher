using System.Windows;
using System.Windows.Controls;
using AccountSwitcher.Core.Games;
using AccountSwitcher.Core.Models;
using AccountSwitcher.Core.Services;
using AccountSwitcher.Manager.Services;

namespace AccountSwitcher.Manager;

/// <summary>
/// Ventana de gestión. Code-behind simple a propósito para el esqueleto.
/// TODO: pasar a MVVM con CommunityToolkit.Mvvm cuando crezca.
/// </summary>
public partial class MainWindow : Window
{
    private readonly SwitcherService _svc = SwitcherService.Create();
    private readonly ShortcutService _shortcuts = new();

    public MainWindow()
    {
        InitializeComponent();
        RefreshAccounts();
    }

    private void RefreshAccounts()
    {
        AccountsGrid.ItemsSource = null;
        AccountsGrid.ItemsSource = _svc.Config.Accounts.ToList();
        FilterAccountCombo();
    }

    private void FilterAccountCombo()
    {
        var launcher = (GamesGrid.SelectedItem as InstalledGame)?.Launcher;
        GameAccountCombo.ItemsSource = _svc.Config.Accounts
            .Where(a => launcher is null || a.Launcher == launcher)
            .ToList();
    }

    // ---------- Cuentas ----------

    private void ImportSteam_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        var added = _svc.ImportSteamAccounts();
        RefreshAccounts();
        Status($"{added} cuenta(s) de Steam importada(s).");
        return Task.CompletedTask;
    });

    private void SaveEpic_Click(object sender, RoutedEventArgs e) => Run(async () =>
    {
        var acc = await _svc.SaveCurrentAsync(LauncherKind.Epic, EpicNameBox.Text);
        EpicNameBox.Clear();
        RefreshAccounts();
        Status($"Sesión de Epic guardada como '{acc.DisplayName}'.");
    });

    private void Switch_Click(object sender, RoutedEventArgs e) => Run(async () =>
    {
        if (AccountsGrid.SelectedItem is not Account acc) { Status("Selecciona una cuenta."); return; }
        Status($"Cambiando a {acc}...");
        await _svc.SwitchAsync(acc.Launcher, acc.Id);
        RefreshAccounts();
        Status($"Listo: {acc}.");
    });

    private void Delete_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (AccountsGrid.SelectedItem is not Account acc) return Task.CompletedTask;
        var ok = MessageBox.Show($"¿Eliminar {acc}? También se borra su sesión guardada.",
            "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok == MessageBoxResult.Yes)
        {
            _svc.RemoveAccount(acc.Id);
            RefreshAccounts();
        }
        return Task.CompletedTask;
    });

    // ---------- Juegos ----------

    private void ScanGames_Click(object sender, RoutedEventArgs e) => Run(async () =>
    {
        Status("Buscando juegos...");
        var games = await Task.Run(() => GameScanner.ScanAll(_svc.Config));
        GamesGrid.ItemsSource = games;
        Status($"{games.Count} juego(s) encontrados.");
    });

    private void GamesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => FilterAccountCombo();

    private void CreateShortcut_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (GamesGrid.SelectedItem is not InstalledGame game) { Status("Selecciona un juego."); return Task.CompletedTask; }
        if (GameAccountCombo.SelectedItem is not Account acc) { Status("Selecciona una cuenta."); return Task.CompletedTask; }

        var profile = _svc.UpsertGameProfile(game, acc);
        var lnk = _shortcuts.CreateDesktopShortcut(profile);
        Status($"Acceso directo creado: {lnk}");
        return Task.CompletedTask;
    });

    // ---------- Helpers ----------

    private async void Run(Func<Task> action)
    {
        try
        {
            IsEnabled = false;
            await action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Status("Error: " + ex.Message);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void Status(string text) => StatusText.Text = text;
}
