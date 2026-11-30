using System;

public sealed partial class TrackPreview
{
    private IndianapolisWidthProfile indianapolisWidthProfile;

    private float IndianapolisRacingWidth(float station, float fallback)
    {
        if (indianapolisWidthProfile?.Layout != customLayout)
            indianapolisWidthProfile = new IndianapolisWidthProfile(customLayout, definition.layoutPoints,
                definition.widthMeters, lapLength);
        return indianapolisWidthProfile.WidthAt(station, fallback);
    }

    private sealed class IndianapolisWidthProfile
    {
        internal readonly TrackLayout Layout;
        private readonly double[] stations;
        private readonly double[] widths;
        private readonly double[] curvatures;

        internal IndianapolisWidthProfile(TrackLayout layout, TrackLayoutPoint[] controls, float defaultWidth, float lap)
        {
            Layout = layout;
            int count = controls.Length;
            stations = new double[count + 1];
            widths = new double[count + 1];
            for (int i = 0; i < count; i++)
            {
                stations[i] = (double)layout.ControlFraction(i) * lap;
                widths[i] = controls[i].widthMeters > 0f ? controls[i].widthMeters : defaultWidth;
            }
            stations[count] = lap;
            widths[count] = widths[0];

            var spans = new double[count];
            var slopes = new double[count];
            for (int i = 0; i < count; i++)
            {
                spans[i] = stations[i + 1] - stations[i];
                if (spans[i] <= 0d)
                    return;
                slopes[i] = (widths[i + 1] - widths[i]) / spans[i];
            }

            // Solve for the shared second derivative at each control of a periodic cubic spline.
            // The diagonally dominant system halves the remaining error on each Jacobi iteration.
            var previous = new double[count];
            var current = new double[count];
            for (int iteration = 0; iteration < 32; iteration++)
            {
                for (int i = 0; i < count; i++)
                {
                    int left = (i + count - 1) % count;
                    int right = (i + 1) % count;
                    current[i] = (6d * (slopes[i] - slopes[left]) - spans[left] * previous[left] -
                        spans[i] * previous[right]) / (2d * (spans[left] + spans[i]));
                }
                (previous, current) = (current, previous);
            }
            curvatures = previous;
        }

        internal float WidthAt(float station, float fallback)
        {
            if (curvatures == null)
                return fallback;
            int control = Array.BinarySearch(stations, (double)station);
            if (control >= 0)
                return (float)widths[control];

            int end = ~control;
            int start = end - 1;
            double span = stations[end] - stations[start];
            double t = (station - stations[start]) / span;
            double u = 1d - t;
            double endCurvature = end == curvatures.Length ? curvatures[0] : curvatures[end];
            return (float)(u * widths[start] + t * widths[end] + span * span / 6d *
                (u * (u * u - 1d) * curvatures[start] + t * (t * t - 1d) * endCurvature));
        }
    }
}
