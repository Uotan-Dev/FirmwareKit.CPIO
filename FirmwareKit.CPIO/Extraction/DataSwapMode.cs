namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Controls byte swapping applied to extracted regular file payloads.
/// </summary>
public enum DataSwapMode
{
    /// <summary>
    /// No swapping is applied.
    /// </summary>
    None = 0,

    /// <summary>
    /// Swap each adjacent byte pair.
    /// </summary>
    SwapBytes,

    /// <summary>
    /// Swap each adjacent 16-bit halfword pair in 32-bit groups.
    /// </summary>
    SwapHalfwords,

    /// <summary>
    /// Apply both byte-pair and halfword-pair swapping.
    /// </summary>
    SwapBoth,
}