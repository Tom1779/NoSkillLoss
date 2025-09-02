using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;

namespace CustomSkillLoss
{
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    public class CustomSkillLossPlugin : BaseUnityPlugin
    {
        public const string PluginGUID = "CustomSkillLoss";
        public const string PluginName = "Custom Skill Loss";
        public const string PluginVersion = "1.0.0";

        private static CustomSkillLossPlugin _instance;
        private Harmony _harmony;
        private DateTime _lastConfigWriteTime;
        private DateTime _lastConfigReloadTime = DateTime.MinValue;
        private float _configCheckTimer = 0f;
        private const float CONFIG_CHECK_INTERVAL = 2f;
        private const double CONFIG_RELOAD_DEBOUNCE_SECONDS = 3.0;

        // Dictionary to map skill types to their config entries
        private static Dictionary<Skills.SkillType, ConfigEntry<float>> _skillLossConfig;

        void Awake()
        {
            _instance = this;
            InitializeConfig();
            SetupConfigMonitoring();
            
            _harmony = new Harmony(PluginGUID);
            _harmony.PatchAll();

            Logger.LogInfo($"{PluginName} {PluginVersion} loaded!");
        }

        void Update()
        {
            _configCheckTimer += UnityEngine.Time.deltaTime;
            if (_configCheckTimer >= CONFIG_CHECK_INTERVAL)
            {
                _configCheckTimer = 0f;
                CheckConfigFileForChanges();
            }
        }

        private void SetupConfigMonitoring()
        {
            try
            {
                if (File.Exists(Config.ConfigFilePath))
                {
                    _lastConfigWriteTime = File.GetLastWriteTime(Config.ConfigFilePath);
                }
                else
                {
                    _lastConfigWriteTime = DateTime.MinValue;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error setting up config monitoring: {ex.Message}");
            }
        }

        private void CheckConfigFileForChanges()
        {
            try
            {
                if (!File.Exists(Config.ConfigFilePath)) return;

                DateTime currentWriteTime = File.GetLastWriteTime(Config.ConfigFilePath);
                
                if (currentWriteTime > _lastConfigWriteTime)
                {
                    var timeSinceLastReload = DateTime.Now - _lastConfigReloadTime;
                    if (timeSinceLastReload.TotalSeconds < CONFIG_RELOAD_DEBOUNCE_SECONDS)
                    {
                        _lastConfigWriteTime = currentWriteTime;
                        return;
                    }
                    
                    _lastConfigWriteTime = currentWriteTime;
                    _lastConfigReloadTime = DateTime.Now;
                    
                    System.Threading.Thread.Sleep(100);
                    Config.Reload();
                    Logger.LogInfo("Config file reloaded successfully!");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error checking config file: {ex.Message}");
            }
        }

        void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }

        private void InitializeConfig()
        {
            _skillLossConfig = new Dictionary<Skills.SkillType, ConfigEntry<float>>();

            // Create config entries for all skills with a loop to reduce repetition
            var skillConfigs = new Dictionary<Skills.SkillType, (string section, string name)>
            {
                // Combat Skills
                { Skills.SkillType.Swords, ("Combat Skills", "Swords") },
                { Skills.SkillType.Knives, ("Combat Skills", "Knives") },
                { Skills.SkillType.Clubs, ("Combat Skills", "Clubs") },
                { Skills.SkillType.Polearms, ("Combat Skills", "Polearms") },
                { Skills.SkillType.Spears, ("Combat Skills", "Spears") },
                { Skills.SkillType.Blocking, ("Combat Skills", "Blocking") },
                { Skills.SkillType.Axes, ("Combat Skills", "Axes") },
                { Skills.SkillType.Bows, ("Combat Skills", "Bows") },
                { Skills.SkillType.Crossbows, ("Combat Skills", "Crossbows") },
                { Skills.SkillType.ElementalMagic, ("Combat Skills", "Elemental Magic") },
                { Skills.SkillType.BloodMagic, ("Combat Skills", "Blood Magic") },
                { Skills.SkillType.Unarmed, ("Combat Skills", "Unarmed") },
                
                // Utility Skills
                { Skills.SkillType.Pickaxes, ("Utility Skills", "Pickaxes") },
                { Skills.SkillType.WoodCutting, ("Utility Skills", "Woodcutting") },
                { Skills.SkillType.Fishing, ("Utility Skills", "Fishing") },
                
                // Crafting Skills
                { Skills.SkillType.Cooking, ("Crafting Skills", "Cooking") },
                { Skills.SkillType.Crafting, ("Crafting Skills", "Crafting") },
                { Skills.SkillType.Farming, ("Crafting Skills", "Farming") },
                
                // Movement Skills
                { Skills.SkillType.Jump, ("Movement Skills", "Jump") },
                { Skills.SkillType.Run, ("Movement Skills", "Run") },
                { Skills.SkillType.Sneak, ("Movement Skills", "Sneak") },
                { Skills.SkillType.Swim, ("Movement Skills", "Swim") },
                { Skills.SkillType.Ride, ("Movement Skills", "Ride") }
            };

            foreach (var kvp in skillConfigs)
            {
                var skillType = kvp.Key;
                var (section, name) = kvp.Value;
                
                _skillLossConfig[skillType] = Config.Bind(
                    section, 
                    $"{name} Loss %", 
                    5f, 
                    new ConfigDescription(
                        $"Percentage of {name.ToLower()} skill lost on death (0-100)", 
                        new AcceptableValueRange<float>(0f, 100f)
                    )
                );
            }
        }

        public static float GetSkillLossPercentage(Skills.SkillType skillType)
        {
            if (_skillLossConfig.TryGetValue(skillType, out ConfigEntry<float> configEntry))
            {
                return configEntry.Value / 100f; // Convert percentage to decimal
            }
            return 0.05f; // Default 5% if skill not found
        }
    }

    [HarmonyPatch(typeof(Skills), "OnDeath")]
    public static class SkillsOnDeathPatch
    {
        static bool Prefix(Skills __instance)
        {
            // Find skill data field
            var dataField = typeof(Skills).GetField("m_skillData", 
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            
            if (dataField == null)
            {
                UnityEngine.Debug.LogError("CustomSkillLoss: Could not find skill data field");
                return true; // Fall back to original method
            }

            var skillDataCollection = dataField.GetValue(__instance);
            if (!(skillDataCollection is System.Collections.IDictionary dict))
            {
                UnityEngine.Debug.LogError("CustomSkillLoss: Skill data is not a dictionary");
                return true;
            }

            int skillsProcessed = 0;
            
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                if (entry.Key is Skills.SkillType skillType && entry.Value != null)
                {
                    if (ProcessSkillData(entry.Value, skillType))
                    {
                        skillsProcessed++;
                    }
                }
            }

            if (Player.m_localPlayer != null && skillsProcessed > 0)
            {
                Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft, "$msg_skills_lowered", 0, null);
            }

            return false; // Prevent original method from running
        }

        private static bool ProcessSkillData(object skillData, Skills.SkillType skillType)
        {
            try
            {
                var skillDataType = skillData.GetType();
                var levelField = skillDataType.GetField("m_level", 
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                var accumulatorField = skillDataType.GetField("m_accumulator", 
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

                if (levelField == null) return false;

                float currentLevel = (float)levelField.GetValue(skillData);
                float lossPercentage = CustomSkillLossPlugin.GetSkillLossPercentage(skillType);
                
                if (lossPercentage > 0f && currentLevel > 0f)
                {
                    float reduction = currentLevel * lossPercentage;
                    float newLevel = UnityEngine.Mathf.Max(0f, currentLevel - reduction);
                    
                    levelField.SetValue(skillData, newLevel);
                    accumulatorField?.SetValue(skillData, 0f);
                    
                    return true;
                }

                return false;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError($"CustomSkillLoss: Error processing {skillType}: {e.Message}");
                return false;
            }
        }
    }
}