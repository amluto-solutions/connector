using AmlutoConnector.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AmlutoConnector.UI;

/// <summary>User name, password and code. The three windows share it.</summary>
public partial class SignInPanel : UserControl
{
    ProfileVm? _vm;
    /// <summary>For the small window: only what the sign-in needs.</summary>
    public bool Small { set { if (value) ((Panel)Change.Parent).Children.Remove(Change); } }
    public SignInPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { Leave(); _vm = DataContext as ProfileVm; if (IsLoaded) Take(); };
        Loaded += (_, _) => { Leave(); Take(); }; Unloaded += (_, _) => Leave();
        KeyDown += (_, e) => { if (e.Key == Key.Enter && _vm?.ShowSignIn == true) { e.Handled = true; Submit(); } };
    }
    void Leave() { if (_vm is null) return; _vm.SignInWanted -= Ready; _vm.PropertyChanged -= Finished; }
    /// <summary>The typed password stays only until the sign-in works or ends.</summary>
    void Finished(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (_vm!.IsConnected || !_vm.IsActive) { if (Pass.Password.Length > 0) Pass.Clear(); if (Code.Text.Length > 0) Code.Clear(); LongCode.Clear(); if (User.Text != _vm.UserName) User.Text = _vm.UserName; } }
    void Take() { if (_vm is null) return; _vm.SignInWanted += Ready; _vm.PropertyChanged += Finished; if (_vm.ShowSignIn) Ready(); }

    /// <summary>Clears the used code and puts the cursor in the first field that needs an answer.</summary>
    void Ready()
    {
        if (_vm!.Message is not null) { Code.Clear(); LongCode.Clear(); }
        if (User.Text.Length == 0) User.Text = _vm.UserName;
        PassLabel.Text = _vm.KeyPassword ? L.T("Password of the private key") : L.T("Password");
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!IsVisible) return;
            Control first = _vm.ShowUser && User.Text.Length == 0 ? User : _vm.ShowPassword && (Pass.Password.Length == 0 || !_vm.ShowCode) ? Pass : _vm.SixDigits ? Code : _vm.OtherCode ? LongCode : Pass;
            if (!(IsKeyboardFocusWithin && first is CodeBox { Text.Length: > 0 })) first.Focus();
        });
    }

    void AllowClick(object s, RoutedEventArgs e) => _vm!.Allow(Window.GetWindow(this));
    void GoClick(object s, RoutedEventArgs e) => Submit();
    void EditClick(object s, RoutedEventArgs e) { _vm!.EditSignIn = true; User.Text = _vm.UserName; _vm.All(); Ready(); }

    void Submit()
    {
        string code = _vm!.SixDigits ? Code.Text : LongCode.Text.Trim();
        if (_vm.ShowUser && User.Text.Trim().Length == 0) { User.Focus(); return; }
        if (_vm.ShowPassword && Pass.Password.Length == 0) { Pass.Focus(); return; }
        if (_vm.ShowCode && (code.Length == 0 || _vm.SixDigits && code.Length < 6)) { (_vm.SixDigits ? (Control)Code : LongCode).Focus(); return; }
        _vm.SignIn(User.Text.Trim(), Pass.Password, code);
        Code.Clear(); LongCode.Clear();
    }
}
