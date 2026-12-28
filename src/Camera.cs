// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using AForge.Video;
using AForge.Video.DirectShow;
namespace OtpBridge
{
// A frame is processed synchronously on the DirectShow thread and never retained.
// Only a heavily reduced aiming guide (32 x 24) and parsed result cross to the UI.
internal sealed class Camera : IDisposable
{
    VideoCaptureDevice video;
    volatile bool closing;
    int pending;
    long last;
    internal static FilterInfo[] Available()
    {
        return new FilterInfoCollection(FilterCategory.VideoInputDevice).Cast<FilterInfo>().ToArray();
    }
    internal Action<Camera, Bitmap, Page, string> Deliver;
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    internal bool Possible { get; private set; }
    internal string Advice { get; private set; }
    // Describe the centre of the reduced guide, not the cause or the QR's focus.
    static string Hint(Bitmap guide, bool possible)
    {
        int sum = 0, count = 0, low = 255, high = 0;
        int x0 = guide.Width / 4, y0 = guide.Height / 4;
        for (int y = y0; y < guide.Height - y0; ++y)
            for (int x = x0; x < guide.Width - x0; ++x)
            {
                var c = guide.GetPixel(x, y);
                int level = (299 * c.R + 587 * c.G + 114 * c.B) / 1000;
                low = Math.Min(low, level);
                high = Math.Max(high, level);
                sum += level;
                ++count;
            }
        if (sum < 45 * count)
            return I18n.T("Mitte dunkel. Helligkeit erhöhen.", "Dark centre. Increase brightness.");
        if (sum > 225 * count)
            return I18n.T("Mitte sehr hell. Reflexionen prüfen.", "Very bright centre. Check for reflections.");
        if (high - low < 40)
            return I18n.T("Wenig Kontrast in der Mitte. Code zentrieren.", "Low central contrast. Centre the code.");
        return possible ? I18n.T("Ruhig halten, Rand frei lassen.", "Hold still and leave a clear margin.")
                        : I18n.T("Code mittig halten, Abstand ändern.", "Centre the code and vary the distance.");
    }
    internal void Start(string moniker, bool fullHD)
    {
        video = new VideoCaptureDevice(moniker);
        var cap = video.VideoCapabilities
                      .Where(x => x.FrameSize.Width >= 640 && x.FrameSize.Width <= (fullHD ? 1920 : 1280) &&
                                  x.FrameSize.Height <= 1080)
                      .OrderByDescending(x => Math.Min(x.FrameSize.Width, x.FrameSize.Height))
                      .ThenByDescending(x => x.FrameSize.Width)
                      .ThenByDescending(x => x.AverageFrameRate)
                      .FirstOrDefault();
        if (cap != null)
            video.VideoResolution = cap;
        video.NewFrame += Frame;
        video.VideoSourceError += Failed;
        video.Start();
    }
    internal void Next()
    {
        Interlocked.Exchange(ref pending, 0);
    }
    void Failed(object sender, VideoSourceErrorEventArgs e)
    {
        Send(null, null,
             I18n.T("Kamera nicht verfügbar. Freigabe und andere Kamera-Apps prüfen.",
                    "Camera unavailable. Check permissions and other camera apps."));
    }
    void Frame(object sender, NewFrameEventArgs e)
    {
        long now = DateTime.UtcNow.Ticks;
        if (closing || now - last < TimeSpan.TicksPerSecond / 5 || Interlocked.Exchange(ref pending, 1) != 0)
            return;
        last = now;
        Bitmap guide = null;
        Page page = null;
        string error = null;
        try
        {
            Advice = null;
            var f = e.Frame;
            if (f.Width > 4096 || f.Height > 2160)
                throw new Refusal(I18n.T("Bitte eine Kamera mit geringerer Auflösung verwenden.",
                                         "Use a camera with a lower resolution."));
            Width = f.Width;
            Height = f.Height;
            guide = new Bitmap(f, 32, Math.Max(1, Math.Min(24, (int)Math.Round(32.0 * Height / Width))));
            bool possible;
            page = Decoder.Frame(f, out possible);
            Possible = possible;
            Advice = page == null ? Hint(guide, possible) : null;
        }
        catch (Refusal ex)
        {
            error = ex.Message;
        }
        catch (Exception)
        {
            error = I18n.T("Kamerabild nicht lesbar. Bitte erneut versuchen.",
                           "Could not read the camera frame. Try again.");
        }
        Send(guide, page, error);
    }
    void Send(Bitmap image, Page page, string error)
    {
        var d = Deliver;
        try
        {
            if (!closing && d != null)
            {
                d(this, image, page, error);
                return;
            }
        }
        catch (Exception)
        {
        }
        if (image != null)
            image.Dispose();
        Next();
    }
    public void Dispose()
    {
        closing = true;
        Deliver = null;
        var v = video;
        video = null;
        if (v == null)
            return;
        v.NewFrame -= Frame;
        v.VideoSourceError -= Failed;
        try
        {
            v.SignalToStop();
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    v.WaitForStop();
                }
                catch (Exception)
                {
                }
            });
        }
        catch (Exception)
        {
        }
    }
}
}
