using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Whether a point on the map is in (or near) any camera's view, so ambient effects off screen skip their work.
    /// The cameras' rects are worked out once a frame; split screen has two.
    /// </summary>
    public static class AmbientView
    {
        static int _frame = -1;
        static readonly Rect[] _views = new Rect[4];
        static int _count;

        public static bool Near(Vector2 point, float margin = 2f)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _count = 0;
                foreach (var camera in Camera.allCameras)
                {
                    if (!camera.orthographic || _count == _views.Length)
                    {
                        continue;
                    }
                    float height = camera.orthographicSize * 2f, width = height * camera.aspect;
                    Vector2 centre = camera.transform.position;
                    _views[_count++] = new Rect(centre.x - width / 2f, centre.y - height / 2f, width, height);
                }
            }
            if (_count == 0)
            {
                return true;
            }
            for (int i = 0; i < _count; i++)
            {
                var view = _views[i];
                if (point.x > view.xMin - margin && point.x < view.xMax + margin && point.y > view.yMin - margin && point.y < view.yMax + margin)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
