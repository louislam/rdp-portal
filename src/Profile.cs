using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Newtonsoft.Json;

namespace RDP_Portal
{
    public class Profile
    {
        public int Id { get; set; }

        private string _name = "";

        public string Name
        {
            get
            {
                if (_name == "")
                {
                    return "<New Profile>";
                }
                return _name;
            }
            set => _name = value;
        }

        public string Filename { get; set; } = "";
        public string Computer { get; set; } = "";
        public string Username { get; set; } = "";

        /**
         * Encrypted Password used by mstsc.exe
         */
        public string GetRDPEncryptedPassword()
        {
            var mstscpw = new Mstscpw();
            return mstscpw.encryptpw(this.Password);
        }

        /**
         * Encrypted Password in config.json
         */
        public string EncryptedPassword { get; set; } = "";

        [JsonIgnore]
        public string Password
        {
            get
            {
                if (EncryptedPassword == "")
                {
                    return EncryptedPassword;
                }
                return EncryptedPassword.Decrypt();
            }
            set => EncryptedPassword = value.Encrypt();
        }

        public string Domain { get; set; } = "";

        // Optional grouping and tagging for profiles
        public string GroupName { get; set; } = "";

        // Advanced settings
        public int DesktopWidth { get; set; } = 1280;
        public int DesktopHeight { get; set; } = 720;
        public int ScreenMode { get; set; } = 1;
        public int UseMultiMon { get; set; } = 0;
        public int ColorDepth { get; set; } = 24;
        public int AudioMode { get; set; } = 0;
        public int RedirectPrinters { get; set; } = 1;
        public int RedirectClipboard { get; set; } = 1;
        public int RedirectDrives { get; set; } = 0;
        public int RedirectPorts { get; set; } = 0;
        public int RedirectSmartCards { get; set; } = 0;
        public int PromptForCredentials { get; set; } = 0;
        public int AuthenticationLevel { get; set; } = 0;
        public int EnableCredSSPSupport { get; set; } = 1;

        // Tags removed per UX decision

        public void PrepareRdpFile()
        {
            var justCreated = false;

            try
            {
                if (String.IsNullOrWhiteSpace(Filename) || Filename == "")
                {
                    var name = Name;
                    if (String.IsNullOrWhiteSpace(name))
                    {
                        name = "profile-" + Guid.NewGuid().ToString().Substring(0, 8);
                    }

                    name = name.Trim();
                    foreach (var c in Path.GetInvalidFileNameChars())
                    {
                        name = name.Replace(c, '_');
                    }
                    Filename = Path.Combine(Config.rdpDir, name + ".rdp");
                }
                else
                {
                    Filename = Config.ResolveRdpFilename(Filename);
                }

                if (!File.Exists(Filename))
                {
                    var file = File.Create(Filename);
                    file.Close();
                    justCreated = true;
                    Logger.Info($"Created new RDP file: {Filename}");
                }

                var lines = File.ReadAllLines(Filename);
                var removeList = new[] {
                    "full address:",
                    "username:",
                    "password",
                    "domain:",
                    "winposstr",
                    "desktopwidth:",
                    "desktopheight:",
                    "screen mode id:",
                    "use multimon:",
                    "session bpp:",
                    "audiomode:",
                    "redirectprinters:",
                    "redirectclipboard:",
                    "drivestoredirect:",
                    "redirectdrives:",
                    "redirectports:",
                    "redirectsmartcards:",
                    "prompt for credentials:",
                    "authentication level:",
                    "enablecredsspsupport:",
                };

                var generated = new List<string>();

                if (Computer != "")
                {
                    generated.Add("full address:s:" + Computer);
                }

                if (Username != "")
                {
                    generated.Add("username:s:" + Username);
                }

                if (Password != "")
                {
                    generated.Add("password 51:b:" + GetRDPEncryptedPassword());
                }

                if (Domain != "")
                {
                    generated.Add("domain:s:" + Domain);
                }

                generated.Add("desktopwidth:i:" + DesktopWidth);
                generated.Add("desktopheight:i:" + DesktopHeight);
                generated.Add("screen mode id:i:" + ScreenMode);
                generated.Add("use multimon:i:" + UseMultiMon);
                generated.Add("session bpp:i:" + ColorDepth);
                generated.Add("audiomode:i:" + AudioMode);
                generated.Add("redirectprinters:i:" + RedirectPrinters);
                generated.Add("redirectclipboard:i:" + RedirectClipboard);
                generated.Add("redirectdrives:i:" + RedirectDrives);
                generated.Add("redirectports:i:" + RedirectPorts);
                generated.Add("redirectsmartcards:i:" + RedirectSmartCards);
                generated.Add("prompt for credentials:i:" + PromptForCredentials);
                generated.Add("authentication level:i:" + AuthenticationLevel);
                generated.Add("enablecredsspsupport:i:" + EnableCredSSPSupport);

                var xBuffer = 10;
                var yBuffer = 25;

                Rectangle resolution = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
                var left = resolution.Size.Width / 2 - DesktopWidth / 2 - xBuffer;
                var top = resolution.Size.Height / 2 - DesktopHeight / 2 - yBuffer;
                var right = resolution.Size.Width / 2 + DesktopWidth / 2 + xBuffer;
                var bottom = resolution.Size.Height / 2 + DesktopHeight / 2 + yBuffer;
                generated.Add($"winposstr:s:0,1,{left},{top},{right},{bottom}");

                if (justCreated)
                {
                    generated.Add("promptcredentialonce:i:0");
                }

                var result = RdpFile.Merge(lines, generated, removeList);

                var writer = new StreamWriter(Filename, false);

                foreach (var line in result)
                {
                    writer.WriteLine(line);
                }

                writer.Close();
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to prepare RDP file for profile: {Name}", ex);
                throw;
            }
        }

        [JsonIgnore] public bool JustAdded { get; set; } = false;

        public void Delete()
        {
            try
            {
                var path = Config.ResolveRdpFilename(Filename);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to delete RDP file: {Filename}", ex);
            }
        }
    }
}
