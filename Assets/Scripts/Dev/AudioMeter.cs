using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Dev only (<see cref="AudioProbe"/>): sits on the AudioListener's object and measures the finished mix, left and
    /// right, as it goes to the speakers. <see cref="Take"/> returns the loudness since the last call.
    /// </summary>
    public class AudioMeter : MonoBehaviour
    {
        readonly object _lock = new();
        double _sumLeft, _sumRight;
        float _peak;
        long _frames;

        void OnAudioFilterRead(float[] data, int channels)
        {
            double left = 0, right = 0;
            float peak = 0f;
            for (int i = 0; i + channels - 1 < data.Length; i += channels)
            {
                float l = data[i], r = channels > 1 ? data[i + 1] : data[i];
                left += l * l;
                right += r * r;
                peak = Mathf.Max(peak, Mathf.Max(Mathf.Abs(l), Mathf.Abs(r)));
            }
            lock (_lock)
            {
                _sumLeft += left;
                _sumRight += right;
                _peak = Mathf.Max(_peak, peak);
                _frames += data.Length / channels;
            }
        }

        /// <summary>RMS loudness of each side in dBFS and the peak since the last call, and how many sample frames it covers.</summary>
        public void Take(out float leftDb, out float rightDb, out float peakDb, out long frames)
        {
            lock (_lock)
            {
                frames = _frames;
                leftDb = Db(_frames > 0 ? System.Math.Sqrt(_sumLeft / _frames) : 0);
                rightDb = Db(_frames > 0 ? System.Math.Sqrt(_sumRight / _frames) : 0);
                peakDb = Db(_peak);
                _sumLeft = _sumRight = 0;
                _peak = 0f;
                _frames = 0;
            }
        }

        public static float Db(double amplitude) => (float)(20.0 * System.Math.Log10(System.Math.Max(amplitude, 1e-6)));
    }
}
