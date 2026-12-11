using System.Collections.Generic;
using UnityEditor;

namespace TextStudio.Editor
{
    [InitializeOnLoad]
    internal sealed class TextStudioKaraokePreparationContributor : ITextStudioPreparationTextContributor
    {
        static TextStudioKaraokePreparationContributor() =>
            TextStudioRuntimePreparation.RegisterTextContributor(new TextStudioKaraokePreparationContributor(), literal: true);

        public void Collect(TextStudioText text, ICollection<string> samples)
        {
            TextStudioKaraokePlayer player = text.GetComponent<TextStudioKaraokePlayer>();
            if (player == null || player.Track == null)
                return;

            foreach (TextStudioKaraokeLine line in player.Track.Lines)
                if (line != null && !string.IsNullOrEmpty(line.Text))
                    samples.Add(line.Text);
        }
    }
}
