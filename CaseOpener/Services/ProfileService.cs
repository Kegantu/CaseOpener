using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>The signed-in user's avatar: taken with the camera or picked from the gallery.</summary>
public interface IProfileService : System.ComponentModel.INotifyPropertyChanged
{
    /// <summary>Full path of the avatar file of the current user, or null.</summary>
    string? AvatarPath { get; }
    bool HasAvatar { get; }
    bool HasNoAvatar { get; }

    /// <summary>"PO" for "Player One": shown in the circle while there is no photo.</summary>
    string Initials { get; }

    Task<bool> TakePhotoAsync();
    Task<bool> PickPhotoAsync();
    void RemoveAvatar();
}

public sealed partial class ProfileService : ObservableObject, IProfileService
{
    private const string KeyPrefix = "avatar.";

    private readonly IMediaPicker _mediaPicker;
    private readonly IPermissionService _permissions;
    private readonly IDialogService _dialogs;
    private readonly ISessionService _session;
    private readonly ILogger<ProfileService> _log;

    public ProfileService(IMediaPicker mediaPicker, IPermissionService permissions, IDialogService dialogs,
        ISessionService session, ILogger<ProfileService> log)
    {
        _mediaPicker = mediaPicker;
        _permissions = permissions;
        _dialogs = dialogs;
        _session = session;
        _log = log;

        // Another user signed in: show that user's avatar.
        _session.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(NotifyAll);
    }

    public string? AvatarPath
    {
        get
        {
            var login = _session.CurrentUser?.Login;
            if (login is null) return null;

            var path = Preferences.Get(KeyPrefix + login.ToLowerInvariant(), string.Empty);
            return path.Length > 0 && File.Exists(path) ? path : null;
        }
    }

    public bool HasAvatar => AvatarPath is not null;
    public bool HasNoAvatar => !HasAvatar;

    public string Initials
    {
        get
        {
            var name = _session.CurrentUser?.DisplayName;
            if (string.IsNullOrWhiteSpace(name)) return "?";

            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(parts.Take(2).Select(p => char.ToUpperInvariant(p[0])));
        }
    }

    public async Task<bool> TakePhotoAsync()
    {
        if (!_mediaPicker.IsCaptureSupported)
        {
            _log.LogWarning("Avatar: this device has no camera");
            await _dialogs.AlertAsync("No camera", "This device has no camera. You can choose a photo from the gallery instead.");
            return false;
        }

        if (!await _permissions.EnsureAsync<Permissions.Camera>(
                "The camera is used only to take your profile picture. The photo stays on this device."))
            return false;

        try
        {
            var photo = await _mediaPicker.CapturePhotoAsync(new MediaPickerOptions { Title = "Take your profile picture" });
            if (photo is null)
            {
                _log.LogInformation("Avatar: taking the photo was cancelled");
                return false;
            }

            return await SaveAsync(photo, "camera");
        }
        catch (FeatureNotSupportedException ex)
        {
            _log.LogWarning(ex, "Avatar: the camera is not supported");
            await _dialogs.AlertAsync("No camera", "The camera is not available on this device.");
        }
        catch (PermissionException ex)
        {
            _log.LogWarning(ex, "Avatar: the camera permission is missing");
            await _dialogs.AlertAsync("Permission needed", "Allow the camera in the app settings to take a photo.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Avatar: could not take the photo");
            await _dialogs.AlertAsync("Could not take the photo", "Something went wrong. Please try again.");
        }

        return false;
    }

    public async Task<bool> PickPhotoAsync()
    {
        // The system photo picker needs no permission: the user hands over only the one picture they choose.
        try
        {
            var photo = await _mediaPicker.PickPhotoAsync(new MediaPickerOptions { Title = "Choose your profile picture" });
            if (photo is null)
            {
                _log.LogInformation("Avatar: choosing a picture was cancelled");
                return false;
            }

            return await SaveAsync(photo, "gallery");
        }
        catch (FeatureNotSupportedException ex)
        {
            _log.LogWarning(ex, "Avatar: picking a photo is not supported");
            await _dialogs.AlertAsync("Not available", "Choosing a photo is not supported on this device.");
        }
        catch (PermissionException ex)
        {
            _log.LogWarning(ex, "Avatar: no permission to read photos");
            await _dialogs.AlertAsync("Permission needed", "Allow access to photos in the app settings.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Avatar: could not pick the photo");
            await _dialogs.AlertAsync("Could not open the photo", "Something went wrong. Please try again.");
        }

        return false;
    }

    public void RemoveAvatar()
    {
        var login = _session.CurrentUser?.Login;
        if (login is null) return;

        DeleteFileQuietly(AvatarPath);
        Preferences.Remove(KeyPrefix + login.ToLowerInvariant());
        _log.LogInformation("Avatar removed for {Login}", login);
        NotifyAll();
    }

    /// <summary>Copies the picture into the app's own folder (the original may be a temporary file) and remembers its path.</summary>
    private async Task<bool> SaveAsync(FileResult photo, string source)
    {
        var login = _session.CurrentUser?.Login;
        if (login is null)
        {
            _log.LogWarning("Avatar: nobody is signed in");
            return false;
        }

        var folder = Path.Combine(FileSystem.AppDataDirectory, "avatars");
        Directory.CreateDirectory(folder);

        // A new file name each time, so the Image control does not keep showing the cached old picture.
        var safe = string.Concat(login.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        var target = Path.Combine(folder, $"{safe}_{DateTime.Now:yyyyMMddHHmmssfff}.jpg");

        await using (var input = await photo.OpenReadAsync())
        await using (var output = File.Create(target))
            await input.CopyToAsync(output);

        var previous = AvatarPath;
        Preferences.Set(KeyPrefix + login.ToLowerInvariant(), target);
        DeleteFileQuietly(previous);

        _log.LogInformation("Avatar of {Login} set from the {Source} ({Size} KB)",
            login, source, new FileInfo(target).Length / 1024);
        MainThread.BeginInvokeOnMainThread(NotifyAll);
        return true;
    }

    private void DeleteFileQuietly(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); }
        catch (Exception ex) { _log.LogDebug(ex, "Could not delete the old avatar {Path}", path); }
    }

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(AvatarPath));
        OnPropertyChanged(nameof(HasAvatar));
        OnPropertyChanged(nameof(HasNoAvatar));
        OnPropertyChanged(nameof(Initials));
    }
}
