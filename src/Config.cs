using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace RDP_Portal
{
    public class Config : IDisposable
    {
        private static Config? _instance;
        private readonly DatabaseContext _db;
        private readonly ProfileRepository _profileRepo;

        public static readonly string rdpDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rdp-files");

        /// <summary>
        /// 解析 .rdp 文件路径：绝对路径原样返回；相对路径优先落在程序目录下。
        /// 若旧版本遗留的文件只存在于当前工作目录，则继续使用它，避免重复生成。
        /// </summary>
        public static string ResolveRdpFilename(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return "";
            }

            if (Path.IsPathRooted(filename))
            {
                return filename;
            }

            var portable = Path.Combine(rdpDir, Path.GetFileName(filename));
            if (!File.Exists(portable))
            {
                var legacy = Path.GetFullPath(filename);
                if (!string.Equals(legacy, portable, StringComparison.OrdinalIgnoreCase) && File.Exists(legacy))
                {
                    return legacy;
                }
            }

            return portable;
        }

        private Config()
        {
            _db = new DatabaseContext();
            _profileRepo = new ProfileRepository(_db);
            Profiles = new BindingList<Profile>();
            Groups = new List<Group>();
        }

        public static Config GetConfig()
        {
            if (_instance == null)
            {
                _instance = new Config();
                _instance.Load();
            }
            return _instance;
        }

        public static async Task<Config> GetConfigAsync()
        {
            if (_instance == null)
            {
                _instance = new Config();
                await Task.Run(() => _instance.Load());
            }
            return _instance;
        }

        public BindingList<Profile> Profiles { get; private set; }
        public List<Group> Groups { get; set; }
        public bool KeepOpening { get; set; } = true;
        public int WindowLeft { get; set; } = -1;
        public int WindowTop { get; set; } = -1;
        public int WindowWidth { get; set; } = 628;
        public int WindowHeight { get; set; } = 658;

        public void ImportProfiles(List<Profile> profiles)
        {
            try
            {
                foreach (var profile in profiles)
                {
                    profile.Id = 0;
                    profile.Id = _profileRepo.InsertProfile(profile);
                    Profiles.Add(profile);
                }
                Logger.Info($"Imported {profiles.Count} profiles");
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to import profiles", ex);
                throw;
            }
        }

        private void Load()
        {
            try
            {
                if (!Directory.Exists(rdpDir))
                {
                    Directory.CreateDirectory(rdpDir);
                    Logger.Info($"Created RDP directory: {rdpDir}");
                }

                var profiles = _profileRepo.GetAllProfiles();
                Profiles = new BindingList<Profile>(profiles);

                var groups = _profileRepo.GetAllGroups();
                Groups = groups;

                LoadSettings();

            }
            catch (Exception ex)
            {
                Logger.Error("Failed to load configuration", ex);
                throw;
            }
        }

        private void LoadSettings()
        {
            try
            {
                var setting = _profileRepo.GetSetting("KeepOpening");
                if (setting != null && bool.TryParse(setting, out bool keepOpening))
                {
                    KeepOpening = keepOpening;
                }

                var left = _profileRepo.GetSetting("WindowLeft");
                if (left != null && int.TryParse(left, out int wl)) WindowLeft = wl;

                var top = _profileRepo.GetSetting("WindowTop");
                if (top != null && int.TryParse(top, out int wt)) WindowTop = wt;

                var width = _profileRepo.GetSetting("WindowWidth");
                if (width != null && int.TryParse(width, out int ww)) WindowWidth = ww;

                var height = _profileRepo.GetSetting("WindowHeight");
                if (height != null && int.TryParse(height, out int wh)) WindowHeight = wh;
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to load settings", ex);
            }
        }

        public void Save()
        {
            try
            {
                foreach (var profile in Profiles)
                {
                    if (profile.Id == 0)
                    {
                        profile.Id = _profileRepo.InsertProfile(profile);
                        Logger.Debug($"Inserted new profile: {profile.Name}");
                    }
                    else
                    {
                        _profileRepo.UpdateProfile(profile);
                        Logger.Debug($"Updated profile: {profile.Name}");
                    }
                }

                _profileRepo.SetSetting("KeepOpening", KeepOpening.ToString());
                _profileRepo.SetSetting("WindowLeft", WindowLeft.ToString());
                _profileRepo.SetSetting("WindowTop", WindowTop.ToString());
                _profileRepo.SetSetting("WindowWidth", WindowWidth.ToString());
                _profileRepo.SetSetting("WindowHeight", WindowHeight.ToString());
                Logger.Info("Configuration saved successfully");
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to save configuration", ex);
                throw;
            }
        }

        public void SaveGroups()
        {
            try
            {
                var existingGroups = _profileRepo.GetAllGroups();
                var existingNames = existingGroups.Select(g => g.GroupName).ToList();

                foreach (var group in Groups)
                {
                    if (!existingNames.Contains(group.GroupName))
                    {
                        _profileRepo.InsertGroup(group);
                        Logger.Info($"Created new group: {group.GroupName}");
                    }
                }

                foreach (var existing in existingGroups)
                {
                    if (!Groups.Any(g => g.GroupName == existing.GroupName))
                    {
                        _profileRepo.DeleteGroup(existing.Id);
                        Logger.Info($"Deleted group: {existing.GroupName}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Failed to save groups", ex);
                throw;
            }
        }

        public void DeleteProfile(Profile profile)
        {
            try
            {
                if (profile.Id > 0)
                {
                    _profileRepo.DeleteProfile(profile.Id);
                }
                Profiles.Remove(profile);
                Logger.Info($"Deleted profile: {profile.Name}");
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to delete profile: {profile.Name}", ex);
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                _db?.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Error("Error disposing config", ex);
            }
        }
    }
}
