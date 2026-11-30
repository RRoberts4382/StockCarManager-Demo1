using UnityEngine;

internal sealed class TireSlideAudioFilter : MonoBehaviour
{
    private volatile TireSlideSynthesis synthesis;

    internal void Bind(TireSlideSynthesis playback) => synthesis = playback;

    private void OnAudioFilterRead(float[] output, int channels)
    {
        var playback = synthesis;
        if (playback == null)
            System.Array.Clear(output, 0, output.Length);
        else
            playback.Read(output, channels);
    }
}
