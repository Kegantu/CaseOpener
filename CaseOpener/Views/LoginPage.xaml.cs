using CaseOpener.ViewModels;

namespace CaseOpener.Views;

public partial class LoginPage : ContentPage
{
    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    // The only way past this screen is to sign in: the Android back button must not close it.
    protected override bool OnBackButtonPressed() => true;
}
