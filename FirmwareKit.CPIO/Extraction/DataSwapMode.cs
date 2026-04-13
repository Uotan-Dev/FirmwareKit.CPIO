namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Controls byte swapping applied to extracted regular file payloads.
/// </summary>
public enum DataSwapMode
{
    None = 0,
    SwapBytes,
    SwapHalfwords,
    SwapBoth,
}