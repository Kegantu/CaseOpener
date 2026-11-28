using CaseOpener.ViewModels;

namespace CaseOpener.Views;

public partial class LoginPage : ContentPage
{
    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is LoginViewModel vm) vm.InitializeCommand.Execute(null);
    }

    // The only way past this screen is to sign in: the Android back button must not close it.
    protected override bool OnBackButtonPressed() => true;
}
