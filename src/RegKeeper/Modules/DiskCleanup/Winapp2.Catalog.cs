namespace RegKeeper.Modules;

public static partial class Winapp2
{
    // Narrow, opt-in alternatives to broad application rules. Keep profiles, sessions, projects and saves out.
    internal const string AdditionalRules = """
        [Журналы Windows Update]
        Section=Windows
        DetectFile=%WinDir%\Logs\WindowsUpdate
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\Logs\WindowsUpdate|*.etl
        [Журналы обновления MoSetup]
        Section=Windows
        DetectFile=%WinDir%\Logs\MoSetup
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\Logs\MoSetup|BlueBox.log;BlueBox.log.bak;BlueBox.log.old
        [Журналы оптимизации доставки]
        Section=Windows
        DetectFile=%WinDir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Logs|*.etl;*.log
        [Временные отчёты об ошибках Windows]
        Section=Windows
        DetectFile1=%ProgramData%\Microsoft\Windows\WER\Temp
        DetectFile2=%LocalAppData%\Microsoft\Windows\WER\Temp
        Warning=дампы могут понадобиться для диагностики сбоев
        FileKey1=%ProgramData%\Microsoft\Windows\WER\Temp|*.tmp;*.dmp;*.mdmp;*.hdmp;*.wer
        FileKey2=%LocalAppData%\Microsoft\Windows\WER\Temp|*.tmp;*.dmp;*.mdmp;*.hdmp;*.wer

        [Кэш загрузок npm]
        Section=Development
        DetectFile=%LocalAppData%\npm-cache\_cacache
        Warning=дождитесь завершения установки пакетов. Для повторной загрузки понадобится интернет
        FileKey1=%LocalAppData%\npm-cache\_cacache|*|RECURSE
        [Журналы npm]
        Section=Development
        DetectFile=%LocalAppData%\npm-cache\_logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%LocalAppData%\npm-cache\_logs|*.log
        [Кэш метаданных pnpm]
        Section=Development
        DetectFile=%LocalAppData%\pnpm-cache\v12\metadata
        Warning=дождитесь завершения установки пакетов. Для повторной загрузки понадобится интернет
        FileKey1=%LocalAppData%\pnpm-cache\v12\metadata|*.jsonl|RECURSE
        [HTTP-кэш pip]
        Section=Development
        DetectFile1=%LocalAppData%\pip\Cache\http-v2
        DetectFile2=%LocalAppData%\pip\Cache\http
        Warning=дождитесь завершения установки пакетов. Для повторной загрузки понадобится интернет
        FileKey1=%LocalAppData%\pip\Cache\http-v2|*|RECURSE
        FileKey2=%LocalAppData%\pip\Cache\http|*|RECURSE
        [HTTP-кэш NuGet]
        Section=Development
        DetectFile=%LocalAppData%\NuGet\v3-cache
        Warning=дождитесь завершения установки пакетов. Для повторной загрузки понадобится интернет
        FileKey1=%LocalAppData%\NuGet\v3-cache|*|RECURSE
        [Кэш кода Visual Studio Code]
        Section=Development
        DetectFile1=%AppData%\Code\CachedData
        DetectFile2=%AppData%\Code - Insiders\CachedData
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%AppData%\Code\CachedData|*|RECURSE
        FileKey2=%AppData%\Code - Insiders\CachedData|*|RECURSE
        [Журналы Visual Studio Code]
        Section=Development
        DetectFile1=%AppData%\Code\logs
        DetectFile2=%AppData%\Code - Insiders\logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%AppData%\Code\logs|*.log|RECURSE
        FileKey2=%AppData%\Code - Insiders\logs|*.log|RECURSE
        [Кэш ресурсов Unreal Engine]
        Section=Development
        DetectFile=%LocalAppData%\UnrealEngine\Common\DerivedDataCache
        Warning=закройте Unreal Engine. Повторная подготовка ресурсов может занять много времени
        FileKey1=%LocalAppData%\UnrealEngine\Common\DerivedDataCache|*.udd|RECURSE

        [Кэш Discord]
        LangSecRef=3021
        DetectFile1=%AppData%\discord\Cache\Cache_Data
        DetectFile2=%AppData%\discordptb\Cache\Cache_Data
        DetectFile3=%AppData%\discordcanary\Cache\Cache_Data
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%AppData%\discord\Cache\Cache_Data|*|RECURSE
        FileKey2=%AppData%\discordptb\Cache\Cache_Data|*|RECURSE
        FileKey3=%AppData%\discordcanary\Cache\Cache_Data|*|RECURSE
        [Веб-кэш Microsoft Teams]
        LangSecRef=3021
        DetectFile=%LocalAppData%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%LocalAppData%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache\Cache_Data|*|RECURSE
        FileKey2=%LocalAppData%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Code Cache|*|RECURSE
        [Веб-кэш Spotify]
        LangSecRef=3021
        DetectFile1=%LocalAppData%\Spotify\Browser\Cache
        DetectFile2=%LocalAppData%\Spotify\Default\Cache
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%LocalAppData%\Spotify\Browser\Cache\Cache_Data|*|RECURSE
        FileKey2=%LocalAppData%\Spotify\Browser\Code Cache|*|RECURSE
        FileKey3=%LocalAppData%\Spotify\Default\Cache\Cache_Data|*|RECURSE
        FileKey4=%LocalAppData%\Spotify\Default\Code Cache|*|RECURSE
        [Кэш шейдеров Blender]
        LangSecRef=3021
        DetectFile=%LocalAppData%\Blender Foundation\Blender\Cache\gl-shader-cache
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%LocalAppData%\Blender Foundation\Blender\Cache\gl-shader-cache|*|RECURSE
        [Журналы и отчёты о сбоях OBS Studio]
        LangSecRef=3021
        DetectFile1=%AppData%\obs-studio\logs
        DetectFile2=%AppData%\obs-studio\crashes
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%AppData%\obs-studio\logs|????-??-??*.txt
        FileKey2=%AppData%\obs-studio\crashes|Crash *.txt

        [Кэш Steam в магазине и сообществе]
        Section=Games
        Product=Steam
        DetectFile=%LocalAppData%\Steam\htmlcache\Default
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%LocalAppData%\Steam\htmlcache\Default\Cache|*|RECURSE
        FileKey2=%LocalAppData%\Steam\htmlcache\Default\Code Cache|*|RECURSE
        FileKey3=%LocalAppData%\Steam\htmlcache\Default\GPUCache|*|RECURSE
        FileKey4=%LocalAppData%\Steam\htmlcache\Default\DawnGraphiteCache|*|RECURSE
        FileKey5=%LocalAppData%\Steam\htmlcache\Default\DawnWebGPUCache|*|RECURSE
        [Кэш Epic Games Launcher]
        Section=Games
        Product=Epic Games Launcher
        DetectFile1=%LocalAppData%\EpicGamesLauncher\Saved\webcache
        DetectFile2=%LocalAppData%\EpicGamesLauncher\Saved\webcache_????
        Warning=закройте Epic Games Launcher. Может потребоваться повторный вход
        FileKey1=%LocalAppData%\EpicGamesLauncher\Saved\webcache|*|RECURSE
        FileKey2=%LocalAppData%\EpicGamesLauncher\Saved\webcache_????|*|RECURSE
        [Кэш Roblox]
        Section=Games
        Product=Roblox
        DetectFile=%LocalAppData%\Roblox\Cache
        Warning=закройте приложение. При следующем запуске кэш создастся заново
        FileKey1=%LocalAppData%\Roblox\Cache|*|RECURSE
        [Журналы Roblox и Roblox Studio]
        Section=Games
        Product=Roblox
        DetectFile=%LocalAppData%\Roblox\logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%LocalAppData%\Roblox\logs|*.log;*.log.gz
        [Журналы Fortnite]
        Section=Games
        Product=Fortnite
        DetectFile=%LocalAppData%\FortniteGame\Saved\Logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%LocalAppData%\FortniteGame\Saved\Logs|*.log
        [Журналы и отчёты о сбоях Minecraft Java]
        Section=Games
        Product=Minecraft
        DetectFile1=%AppData%\.minecraft\logs
        DetectFile2=%AppData%\.minecraft\crash-reports
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%AppData%\.minecraft\logs|*.log;*.log.gz
        FileKey2=%AppData%\.minecraft\crash-reports|crash-*.txt

        [Кэш страниц Google Chrome]
        Section=Google Chrome Web Browser
        DetectFile=%LocalAppData%\Google\Chrome\User Data\*\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Google\Chrome\User Data\*\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Microsoft Edge]
        Section=Microsoft Edge Web Browser
        DetectFile=%LocalAppData%\Microsoft\Edge\User Data\*\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Microsoft\Edge\User Data\*\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Brave]
        Section=Brave Web Browser
        DetectFile=%LocalAppData%\BraveSoftware\Brave-Browser\User Data\*\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\BraveSoftware\Brave-Browser\User Data\*\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Яндекс Браузера]
        Section=Yandex Web Browser
        DetectFile=%LocalAppData%\Yandex\YandexBrowser\User Data\*\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Yandex\YandexBrowser\User Data\*\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Vivaldi]
        Section=Vivaldi Web Browser
        DetectFile=%LocalAppData%\Vivaldi\User Data\*\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Vivaldi\User Data\*\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Opera и Opera GX]
        Section=Opera Web Browser
        DetectFile1=%LocalAppData%\Opera Software\Opera Stable\Cache\Cache_Data
        DetectFile2=%LocalAppData%\Opera Software\Opera Stable\Default\Cache\Cache_Data
        DetectFile3=%LocalAppData%\Opera Software\Opera GX Stable\Cache\Cache_Data
        DetectFile4=%LocalAppData%\Opera Software\Opera GX Stable\Default\Cache\Cache_Data
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Opera Software\Opera Stable\Cache\Cache_Data|*|RECURSE
        FileKey2=%LocalAppData%\Opera Software\Opera Stable\Default\Cache\Cache_Data|*|RECURSE
        FileKey3=%LocalAppData%\Opera Software\Opera GX Stable\Cache\Cache_Data|*|RECURSE
        FileKey4=%LocalAppData%\Opera Software\Opera GX Stable\Default\Cache\Cache_Data|*|RECURSE
        [Кэш страниц Firefox]
        Section=Mozilla Firefox Web Browser
        DetectFile=%LocalAppData%\Mozilla\Firefox\Profiles\*\cache2\entries
        Warning=закройте браузер. Страницы загрузятся заново
        FileKey1=%LocalAppData%\Mozilla\Firefox\Profiles\*\cache2\entries|*|RECURSE
        """;
}
