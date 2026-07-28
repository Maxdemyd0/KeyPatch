namespace KeyPatch;

public class CorrectionEntry
{
    public string Typed { get; set; } = string.Empty;

    public string Replacement { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;
}
