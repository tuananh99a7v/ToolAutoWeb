namespace ToolAutoWeb.Core.Models;

/// <summary>Bound from the "Automation" section of appsettings.json.</summary>
public sealed class AutomationOptions
{
    public bool Headless { get; set; } = true;
    public int SlowMoMs { get; set; } = 0;
    public string StorageStateDirectory { get; set; } = "storage-states";
    public bool EncryptStorageState { get; set; } = false;
}
