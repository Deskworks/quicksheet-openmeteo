# quicksheet-openmeteo

Live weather forecasts on your desktop wallpaper — powered by [Open-Meteo](https://open-meteo.com/), **free, no API key required**.

Part of the [QuickSheet](https://github.com/cemheren/QuickSheet) extension ecosystem.

## Usage

In any QuickSheet cell, type:

```
weather: London
weather: Tokyo, JP
weather: New York
weather: 51.5,-0.12
```

## Output (2×5 cells)

```
☀️ London, United Kingdom    │ Clear sky
🌡️  18°C                      │ Feels like 16°C
💨 14 km/h →                  │ 💧 62% humidity
🌧️ 0.0 mm precip              │ 🔽 1018 hPa
Updated 14:32 UTC
```

Weather data auto-refreshes every 5 minutes.

## Install

```
ext: github:Deskworks/quicksheet-openmeteo
```

## Data sources

- **Geocoding:** [Open-Meteo Geocoding API](https://open-meteo.com/en/docs/geocoding-api) (city → lat/lon)
- **Weather:** [Open-Meteo Forecast API](https://open-meteo.com/en/docs) (WMO weather codes, temperature, wind, humidity, precipitation)
- **Cache:** 5-minute in-process cache — minimal API calls

## Parameters

| Input format        | Example                |
|---------------------|------------------------|
| City name           | `weather: Paris`       |
| City + country code | `weather: Paris, FR`   |
| Coordinates         | `weather: 48.85,2.35`  |

## Requirements

- .NET 9 SDK
- Internet access (HTTPS to open-meteo.com)

## License

MIT
