namespace TextStudio
{
    /// <summary>
    /// Optional capability on a registered frame composer. Supplies per-unit travel times to the owning
    /// reveal schedule. The provider owns path sampling and uses the resulting frame transition for pose.
    /// </summary>
    public interface ITextStudioPathRevealSource
    {
        /// <summary>Returns false when timing is inactive. Change the revision when arrivals depend on new path data or settings.</summary>
        bool TryGetPathRevealRevision(out uint revision);

        /// <summary>Returns the minimum time, in seconds of the reveal clock, for a placed unit to arrive. The schedule accepts values from zero to 100 seconds.</summary>
        float GetMinimumAppearanceDuration(int unitIndex, in GlyphPlacement placement);
    }
}
