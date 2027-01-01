using BookHeaven.Core.Abstractions;
using Microsoft.AspNetCore.Components;

namespace BookHeaven.Server.Services;

public sealed class AlertService(ISnackbar snackbar, IDialogService dialogService) : IAlertService
{
    public async Task ShowAlertAsync(string title, string message, string? cancel = null)
    {
        await dialogService.ShowMessageBoxAsync(title, message, cancel ?? Core.Localization.Translations.OK);
    }

    public async Task<bool> ShowConfirmationAsync(string title, string message, string? accept = null, string? cancel = null)
    {
        var result = await dialogService.ShowMessageBoxAsync(
            title,
            (MarkupString)message,
            accept ?? Core.Localization.Translations.YES,
            cancel ?? Core.Localization.Translations.NO);
        return result == true;
    }

    public Task<string> ShowPromptAsync(string title, string message, string? accept = null, string? cancel = null)
    {
        throw new NotImplementedException();
    }

    public Task ShowToastAsync(string message, AlertSeverity severity = AlertSeverity.Info)
    {
        var mudSeverity = severity switch
        {
            AlertSeverity.Info => Severity.Info,
            AlertSeverity.Error => Severity.Error,
            AlertSeverity.Warning => Severity.Warning,
            AlertSeverity.Success => Severity.Success,
            _ => Severity.Normal
        };
        
        snackbar.Add(message, mudSeverity);
        return Task.CompletedTask;
    }
}