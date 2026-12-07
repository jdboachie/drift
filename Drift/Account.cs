using System;
using System.Linq;
using System.Threading.Tasks;
using Drift.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Drift;

/// <summary>
/// The account button at the end of the sidebar's top row (Above the page, Settings › General › Layout), as Dia has
/// its avatar: the Microsoft account the Profile you're on is signed in to, the one Drift signs you in to Microsoft
/// sites with (MicrosoftSignIn.cs). Each Profile keeps its own cookies, so each shows its own:
/// <list type="bullet">
/// <item>Windows' account, with its picture, while automatic sign-in is on;</item>
/// <item>another account, signed in by hand with automatic sign-in off: Drift can't tell whose, so no one's picture;</item>
/// <item>none: an outline.</item>
/// </list>
/// Clicking it opens Settings › Account.
/// </summary>
public sealed partial class MainWindow
{
    private enum AccountState { Windows, Other, SignedOut }

    private AccountState _accountState = AccountState.Windows;

    private void ShowAccount() => _ = ShowAccountAsync();

    /// <summary>Shows the button (only Above the page, and not in a private window) with the shown Profile's account.</summary>
    private async Task ShowAccountAsync()
    {
        var button = Toolbar.AccountButton;
        var shown = PageBarsShown && !_private;
        button.Visibility = Ui.Shown(shown);
        if (!shown) return;
        // Before the Profiles are read, there's none to show yet.
        if (_profileShown is not { } profile) return;
        if (WindowsAccount.Loaded is null) await WindowsAccount.PreloadAsync();
        var state = await AccountStateOfAsync(profile);
        if (profile != _profileShown) return;
        _accountState = state;
        var picture = Toolbar.AccountPicture;
        picture.Visibility = Ui.Shown(state != AccountState.SignedOut);
        Toolbar.AccountSignedOut.Visibility = Ui.Shown(state == AccountState.SignedOut);
        var windows = state == AccountState.Windows ? WindowsAccount.Loaded : null;
        picture.DisplayName = windows?.Name ?? "";
        picture.ProfilePicture = windows is null ? null : WindowsAccount.Picture;
        var label = AccountLabel(state);
        ToolTipService.SetToolTip(button, label);
        AutomationProperties.SetName(button, label);
    }

    private async Task<AccountState> AccountStateOfAsync(Profile profile)
    {
        // Windows signs every Profile in, as it's asked.
        if (EngineSignsIn == true) return AccountState.Windows;
        // Without it, only a sign-in the Profile kept, which Drift can't put a name to.
        return await HasMicrosoftSignInAsync(profile.Engine) switch
        {
            true => AccountState.Other,
            false => AccountState.SignedOut,
            // No page of it open to ask: as it was.
            null => _accountState,
        };
    }

    /// <summary>
    /// Whether the engine profile keeps a sign-in to Microsoft: the sign-in pages' own cookies (work or school accounts'
    /// ESTSAUTH, personal accounts' on login.live.com). Null with no page of it open to ask.
    /// </summary>
    private async Task<bool?> HasMicrosoftSignInAsync(EngineProfile engine)
    {
        var core = AllTabs.Where(t => EngineOf(t).Id.Equals(engine.Id, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.View.CoreWebView2).FirstOrDefault(c => c is not null);
        if (core is null) return null;
        try
        {
            foreach (var site in new[] { "https://login.microsoftonline.com", "https://login.live.com" })
                foreach (var cookie in await core.CookieManager.GetCookiesAsync(site))
                    if (MicrosoftSites.IsSignInCookie(cookie.Name)) return true;
            return false;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string AccountLabel(AccountState state) => state switch
    {
        AccountState.Windows when WindowsAccount.Loaded is { } account => account.Email is { } email ? $"{account.Name} ({email})" : account.Name ?? "Your Windows account",
        AccountState.SignedOut => "Not signed in",
        _ => "Microsoft account",
    };

    internal void Account_Click(object sender, RoutedEventArgs e)
    {
        SettingsWindow.Open(this, "accounts");
        // Since it was drawn a page may have signed in or out.
        ShowAccount();
    }
}
