using BIBI.Player.ViewModels.Windows;
using Core.Services.Favorites;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
namespace BIBI.Player.Views.Windows;
public partial class MainWindow : INavigationWindow
{
    public MainWindowViewModel ViewModel { get; }
    private readonly FavoritesService _service;

    public MainWindow(
        MainWindowViewModel viewModel,
        INavigationViewPageProvider navigationViewPageProvider,
        INavigationService navigationService
    )
    {
        _service = new FavoritesService();
        LoadData();
        ViewModel = viewModel;
        DataContext = this;

        SystemThemeWatcher.Watch(this);

        InitializeComponent();
        SetPageService(navigationViewPageProvider);

        navigationService.SetNavigationControl(RootNavigation);
    }

    private void LoadData()
    {
        //dgFavorites.ItemsSource = _service.GetAllFavorites();
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        //_service.AddFavorite(txtTitle.Text, txtDescription.Text);
        //LoadData();
        //txtTitle.Clear();
        //txtDescription.Clear();
    }


    #region INavigationWindow methods

    public INavigationView GetNavigation() => RootNavigation;

    public bool Navigate(Type pageType) => RootNavigation.Navigate(pageType);

    public void SetPageService(INavigationViewPageProvider navigationViewPageProvider) => RootNavigation.SetPageProviderService(navigationViewPageProvider);

    public void ShowWindow() => Show();

    public void CloseWindow() => Close();

    #endregion INavigationWindow methods

    /// <summary>
    /// Raises the closed event.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        // Make sure that closing this window will begin the process of closing the application.
        Application.Current.Shutdown();
    }

    INavigationView INavigationWindow.GetNavigation()
    {
        throw new NotImplementedException();
    }

    public void SetServiceProvider(IServiceProvider serviceProvider)
    {
        throw new NotImplementedException();
    }
}
