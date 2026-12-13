# Proximity Target

A Dalamud plugin for Final Fantasy XIV that targets a specific, named player when they come within a set distance of you.

## Install

1. In game, open `/xlsettings` → **Experimental** → **Custom Plugin Repositories**.
2. Add this URL and click **+**, then **Save and Close**:

```
   https://raw.githubusercontent.com/123uhu4/ProximityTarget/main/repo.json
   ```

3. Open `/xlplugins`, find **Proximity Target** under All Plugins and install it.

## Usage

Open the settings window from the plugin list, or use `/ptarget`:

|Command|What it does|
|-|-|
|`/ptarget`|Show current settings|
|`/ptarget ui`|Open the settings window|
|`/ptarget set Firstname Lastname`|Choose who to target|
|`/ptarget clear`|Clear the name|
|`/ptarget on` / `off`|Enable or disable|
|`/ptarget radius <yalms>`|Distance that triggers targeting|
|`/ptarget interval <seconds>`|How often it re-targets while they stay in range|
|`/ptarget retarget \[on\|off]`|Keep re-targeting them while in range|
|`/ptarget check`|Run a check now and explain what it sees|

## Notes

* The person must be loaded in your client (roughly within 100 yalms and in your instance).
* Third-party tools are not permitted by Square Enix's terms of service. Use at your own risk.
* Intended for finding people who expect to be found, such as friends and party members.

## Building

Requires the .NET 10 SDK and a Dalamud install from XIVLauncher.

```
dotnet build -c Release
```

