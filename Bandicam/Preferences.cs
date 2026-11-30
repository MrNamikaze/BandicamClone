using System;
using System.Configuration;
using System.IO;

namespace Bandicam
{
    internal sealed class Preferences : ApplicationSettingsBase
    {
        [UserScopedSetting, DefaultSettingValue("")]
        public string Folder
        {
            get
            {
                string value = (string)this["Folder"];
                return string.IsNullOrWhiteSpace(value)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Studio Rekam") : value;
            }
            set { this["Folder"] = value; }
        }

        [UserScopedSetting, DefaultSettingValue("30")]
        public int Fps { get { return (int)this["Fps"]; } set { this["Fps"] = value; } }
        [UserScopedSetting, DefaultSettingValue("1")]
        public int Quality { get { return (int)this["Quality"]; } set { this["Quality"] = value; } }
        [UserScopedSetting, DefaultSettingValue("True")]
        public bool Cursor { get { return (bool)this["Cursor"]; } set { this["Cursor"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool SystemAudio { get { return (bool)this["SystemAudio"]; } set { this["SystemAudio"] = value; } }
        [UserScopedSetting, DefaultSettingValue("True")]
        public bool MinimizeOnRecord { get { return (bool)this["MinimizeOnRecord"]; } set { this["MinimizeOnRecord"] = value; } }
        [UserScopedSetting, DefaultSettingValue("True")]
        public bool GlobalKeys { get { return (bool)this["GlobalKeys"]; } set { this["GlobalKeys"] = value; } }
        [UserScopedSetting, DefaultSettingValue("JPG - High quality")]
        public string ImageFormat { get { return (string)this["ImageFormat"]; } set { this["ImageFormat"] = value; } }
        [UserScopedSetting, DefaultSettingValue("0")]
        public int StopMinutes { get { return (int)this["StopMinutes"]; } set { this["StopMinutes"] = value; } }
        [UserScopedSetting, DefaultSettingValue("")]
        public string RecentAreas { get { return (string)this["RecentAreas"]; } set { this["RecentAreas"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool FullscreenBar { get { return (bool)this["FullscreenBar"]; } set { this["FullscreenBar"] = value; } }
        [UserScopedSetting, DefaultSettingValue("123")]
        public int RecordShortcut { get { return (int)this["RecordShortcut"]; } set { this["RecordShortcut"] = value; } }
        [UserScopedSetting, DefaultSettingValue("65659")]
        public int PauseShortcut { get { return (int)this["PauseShortcut"]; } set { this["PauseShortcut"] = value; } }
        [UserScopedSetting, DefaultSettingValue("122")]
        public int ImageShortcut { get { return (int)this["ImageShortcut"]; } set { this["ImageShortcut"] = value; } }
        [UserScopedSetting, DefaultSettingValue("True")]
        public bool RecordKeyEnabled { get { return (bool)this["RecordKeyEnabled"]; } set { this["RecordKeyEnabled"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool PauseKeyEnabled { get { return (bool)this["PauseKeyEnabled"]; } set { this["PauseKeyEnabled"] = value; } }
        [UserScopedSetting, DefaultSettingValue("True")]
        public bool ImageKeyEnabled { get { return (bool)this["ImageKeyEnabled"]; } set { this["ImageKeyEnabled"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool RepeatImages { get { return (bool)this["RepeatImages"]; } set { this["RepeatImages"] = value; } }
        [UserScopedSetting, DefaultSettingValue("1.0")]
        public decimal ImageInterval { get { return (decimal)this["ImageInterval"]; } set { this["ImageInterval"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool ImageCursor { get { return (bool)this["ImageCursor"]; } set { this["ImageCursor"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool LogoEnabled { get { return (bool)this["LogoEnabled"]; } set { this["LogoEnabled"] = value; } }
        [UserScopedSetting, DefaultSettingValue("")]
        public string LogoPath { get { return (string)this["LogoPath"]; } set { this["LogoPath"] = value; } }
        [UserScopedSetting, DefaultSettingValue("15")]
        public int LogoWidthPercent { get { return (int)this["LogoWidthPercent"]; } set { this["LogoWidthPercent"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool ShutterSound { get { return (bool)this["ShutterSound"]; } set { this["ShutterSound"] = value; } }
        [UserScopedSetting, DefaultSettingValue("100")]
        public int JpegQuality { get { return (int)this["JpegQuality"]; } set { this["JpegQuality"] = value; } }
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool ClickEffects { get { return (bool)this["ClickEffects"]; } set { this["ClickEffects"] = value; } }
        [UserScopedSetting, DefaultSettingValue("")]
        public string CameraOverlay { get { return (string)this["CameraOverlay"]; } set { this["CameraOverlay"] = value; } }
        [UserScopedSetting, DefaultSettingValue("192")]
        public int AudioKbps { get { return (int)this["AudioKbps"]; } set { this["AudioKbps"] = value; } }
    }
}
