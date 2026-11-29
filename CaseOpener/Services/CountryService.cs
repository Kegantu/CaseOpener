using System.Globalization;
using CaseOpener.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

public sealed record CountryResult(bool Success, string Message);

/// <summary>The country the user lives in, and the price level that goes with it.</summary>
public interface ICountryService : System.ComponentModel.INotifyPropertyChanged
{
    CountryInfo Current { get; }

    /// <summary>Raised ONCE after the country has changed (can arrive on any thread). Prefer it over PropertyChanged.</summary>
    event EventHandler? CountryChanged;

    /// <summary>Where <see cref="Current"/> came from: "Device region", "Chosen manually" or "Detected by location".</summary>
    string SourceText { get; }

    /// <summary>Base price of a case → price in the current country (rounded to 5 coins, at least 5).</summary>
    int PriceFor(int basePrice);

    void SetManual(string code);
    void UseDeviceRegion();

    /// <summary>Gets the GPS position (asks for the location permission) and finds the country of that place.</summary>
    Task<CountryResult> DetectByLocationAsync();
}

public sealed partial class CountryService : ObservableObject, ICountryService
{
    private const string CodeKey = "country.code";
    private const string SourceKey = "country.source";
    private const string SourceDevice = "device", SourceManual = "manual", SourceLocation = "location";

    private readonly IGeolocation _geolocation;
    private readonly IGeocoding _geocoding;
    private readonly IPermissionService _permissions;
    private readonly ILogger<CountryService> _log;

    public CountryService(IGeolocation geolocation, IGeocoding geocoding, IPermissionService permissions,
        ILogger<CountryService> log)
    {
        _geolocation = geolocation;
        _geocoding = geocoding;
        _permissions = permissions;
        _log = log;

        var source = Preferences.Get(SourceKey, SourceDevice);
        var code = source == SourceDevice ? DeviceRegionCode() : Preferences.Get(CodeKey, DeviceRegionCode());

        current = CountryCatalog.Find(code);
        sourceKind = source;
        _log.LogInformation("Country: {Country} ({Source}), price factor {Factor}", current.Code, source, current.PriceFactor);
    }

    public event EventHandler? CountryChanged;

    private CountryInfo current;
    private string sourceKind;

    public CountryInfo Current => current;

    public string SourceText => sourceKind switch
    {
        SourceManual => "Chosen manually",
        SourceLocation => "Detected by location",
        _ => "Device (SIM / region)"
    };

    public int PriceFor(int basePrice) =>
        Math.Max(5, (int)Math.Round(basePrice * Current.PriceFactor / 5.0, MidpointRounding.AwayFromZero) * 5);

    public void SetManual(string code) => Apply(code, SourceManual);

    public void UseDeviceRegion() => Apply(DeviceRegionCode(), SourceDevice);

    public async Task<CountryResult> DetectByLocationAsync()
    {
        if (!await _permissions.EnsureAsync<Permissions.LocationWhenInUse>(
                "Your location is used once, to find the country you are in and show the prices for it. It is not stored or sent anywhere."))
            return new CountryResult(false, "Location permission was not granted. You can choose the country manually.");

        try
        {
            var request = new GeolocationRequest(GeolocationAccuracy.Low, TimeSpan.FromSeconds(10));
            var location = await _geolocation.GetLocationAsync(request)
                           ?? await _geolocation.GetLastKnownLocationAsync();
            if (location is null)
            {
                _log.LogWarning("Country detection: no position available");
                return new CountryResult(false, "Could not get your position. Choose the country manually.");
            }

            var places = await _geocoding.GetPlacemarksAsync(location.Latitude, location.Longitude);
            var code = places?.FirstOrDefault()?.CountryCode;
            if (string.IsNullOrEmpty(code))
            {
                _log.LogWarning("Country detection: the position could not be matched to a country");
                return new CountryResult(false, "Could not find the country for your position. Choose it manually.");
            }

            Apply(code, SourceLocation);
            return new CountryResult(true, $"Detected: {Current.Display}.");
        }
        catch (FeatureNotEnabledException ex)
        {
            _log.LogWarning(ex, "Country detection: location services are switched off");
            return new CountryResult(false, "Location services are switched off. Turn on GPS or choose the country manually.");
        }
        catch (FeatureNotSupportedException ex)
        {
            _log.LogWarning(ex, "Country detection: not supported on this device");
            return new CountryResult(false, "This device cannot determine the location. Choose the country manually.");
        }
        catch (PermissionException ex)
        {
            _log.LogWarning(ex, "Country detection: permission missing");
            return new CountryResult(false, "Location permission is missing. Choose the country manually.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Country detection failed");
            return new CountryResult(false, "Could not detect the country. Choose it manually.");
        }
    }

    private void Apply(string code, string source)
    {
        var country = CountryCatalog.Find(code);

        Preferences.Set(SourceKey, source);
        Preferences.Set(CodeKey, country.Code);

        // Both fields first, then ONE notification (not one per property).
        sourceKind = source;
        current = country;
        _log.LogInformation("Country set to {Country} ({Source}); {Note}", country.Code, source, country.PriceNote);

        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(SourceText));
        CountryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The country of the device. On Android the SIM / mobile-network country is used first: the "region" of the
    /// phone follows its LANGUAGE (a Russian-language phone reports RU), which says nothing about where the user lives.
    /// </summary>
    private static string DeviceRegionCode()
    {
#if ANDROID
        try
        {
            if (Android.App.Application.Context.GetSystemService(Android.Content.Context.TelephonyService)
                is Android.Telephony.TelephonyManager telephony)
            {
                var iso = !string.IsNullOrEmpty(telephony.SimCountryIso) ? telephony.SimCountryIso : telephony.NetworkCountryIso;
                if (!string.IsNullOrEmpty(iso)) return iso.ToUpperInvariant(); // no permission needed for these two
            }
        }
        catch (Exception)
        {
            // fall through to the culture
        }
#endif
        try { return RegionInfo.CurrentRegion.TwoLetterISORegionName; }
        catch (Exception) { return CountryCatalog.Other.Code; }
    }
}
