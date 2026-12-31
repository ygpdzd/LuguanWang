using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LuguanWang.Ui.Match;

internal sealed partial class HudBlockWindow
{
    private readonly Grid _host = new();
    private Canvas _joined;
    private FrameworkElement _details;
    private Border _tools;
    private Rect _buttonRect, _panelRect;
    internal bool Expanded => _details != null;
    internal Border Button => _surface;
    internal Point ButtonOffset => Expanded ? _buttonRect.TopLeft : new Point();

    internal void SetDetails(FrameworkElement details, FrameworkElement tools = null)
    {
        if (ReferenceEquals(_details, details)) return;
        if (details != null && _details == null) BeforeExpand?.Invoke();
        _host.Children.Clear();
        if (_joined != null)
        {
            _joined.Children.Clear();
            _joined = null;
        }
        if (_tools != null) _tools.Child = null;
        if (_details is Codex.CodexPanel old) old.DockTools(false);
        _details = details;
        _tools = null;
        if (details == null) _host.Children.Add(_surface);
        else
        {
            if (details is Codex.CodexPanel codex) tools = codex.DockTools(true);
            _joined = new Canvas();
            _joined.Children.Add(new Path { Fill = Skin.HudSurface, Stroke = Skin.Alpha(Skin.Gold,0x88),
                StrokeThickness = 1, IsHitTestVisible = false });
            _joined.Children.Add(details);
            if (tools != null)
            {
                tools.VerticalAlignment = VerticalAlignment.Center;
                _tools = new Border { Child = tools, Padding = new Thickness(6,0,8,0), ClipToBounds = true };
                _joined.Children.Add(_tools);
            }
            _joined.Children.Add(_surface);
            _host.Children.Add(_joined);
            _panelRect = Rect.Empty;
        }
        if (FixedSlot.HasValue) Place(_gx,_gy,_gw,_gh);
        else if (Dock != null) Dock.Place(this);
        else if (_gw > 0 && _gh > 0) Place(_gx,_gy,_gw,_gh);
    }

    internal void LayoutCodex(Rect button, Rect panel)
    {
        _details.Width = Math.Max(1,panel.Width-4);
        _details.Height = Math.Max(1,panel.Height-4);
        _details.Margin = new Thickness(2);
        Join(button,panel);
    }

    // Compose the button and the list in one HWND. Only their shared outline is painted.
    internal Point Join(Rect button, Rect panel)
    {
        double leftRoom = button.Left-panel.Left, rightRoom = panel.Right-button.Right;
        bool before = leftRoom > rightRoom;
        double room = Math.Max(leftRoom,rightRoom);
        bool separate = _tools != null && (FixedSlot.HasValue || room < (_positionKey == "history" ? 68 : 174));
        const double extra = 58;
        var origin = new Point(Math.Min(button.Left,panel.Left), Math.Min(button.Top,panel.Top));
        button.Offset(-origin.X,-origin.Y);
        panel.Offset(-origin.X,-origin.Y);
        if (_buttonRect == button && _panelRect == panel)
        {
            if (separate && Dock != null) _details.Height = Math.Max(1, panel.Height - extra - 4);
            return origin;
        }
        _buttonRect = button;
        _panelRect = panel;
        _joined.Width = Math.Max(button.Right,panel.Right);
        _joined.Height = Math.Max(button.Bottom,panel.Bottom);
        Canvas.SetLeft(_surface,button.Left);
        Canvas.SetTop(_surface,button.Top);
        Canvas.SetLeft(_details,panel.Left);
        Canvas.SetTop(_details,panel.Top);
        var outline = (Path)_joined.Children[0];
        Rect body = panel;
        if (_tools != null)
        {
            if (!separate)
            {
                _tools.Width = room;
                _tools.Height = button.Height;
                Canvas.SetLeft(_tools,before ? panel.Left : button.Right);
                Canvas.SetTop(_tools,button.Top);
                body.Union(button);
            }
            else
            {
                _tools.Width = panel.Width;
                _tools.Height = extra;
                Canvas.SetLeft(_tools,panel.Left);
                Canvas.SetTop(_tools,panel.Top);
                Canvas.SetTop(_details,panel.Top+extra);
                if (Dock != null) _details.Height = Math.Max(1,panel.Height-extra-4);
            }
        }
        RectangleGeometry Rim(Rect r) => new(new Rect(r.X+.5,r.Y+.5,
            Math.Max(0,r.Width-1),Math.Max(0,r.Height-1)),9,9);
        if (body.Contains(_buttonRect)) outline.Data = Rim(body);
        else
        {
            // Do not paint or intercept clicks in the unused part of a short row.
            var tab = _buttonRect;
            if (tab.Bottom <= body.Top+.1) tab.Height += 10;
            else if (tab.Top >= body.Bottom-.1) { tab.Y -= 10; tab.Height += 10; }
            else if (tab.Right <= body.Left+.1) tab.Width += 10;
            else { tab.X -= 10; tab.Width += 10; }
            outline.Data = Geometry.Combine(Rim(body),Rim(tab),GeometryCombineMode.Union,null);
        }
        return origin;
    }

    private void PlaceJoined(double gx,double gy,double gw,double gh)
    {
        var infinite = new Size(double.PositiveInfinity,double.PositiveInfinity);
        _surface.Measure(infinite);
        var size = _surface.DesiredSize;
        bool history = _positionKey == "history", watch = _positionKey == "watch";
        var lane = MatchHud.PortraitSlotLayout.ReservedLane(gw,gh);
        double x = _positionSaved ? _offX : history ? 6 : gw-size.Width-8;
        double y = _positionSaved ? _offY : watch ? 78 : gh-size.Height-(history ? 102 : 8);
        x = Math.Clamp(x,0,Math.Max(0,gw-size.Width));
        y = Math.Clamp(y,0,Math.Max(0,gh-size.Height));
        if (history && lane.IntersectsWith(new Rect(x,y,size.Width,size.Height)))
            x = x+size.Width/2 > lane.Left+lane.Width/2 && lane.Right+size.Width <= gw
                ? lane.Right : Math.Max(0,lane.Left-size.Width);
        if (!_positionSaved) { _offX=x; _offY=y; }
        if (!Expanded) { MoveTo(gx+x,gy+y); return; }
        var anchor = new Rect(x,y,size.Width,size.Height);
        if (history && _details is Viewbox { Child: Border frame } box)
        {
            double width = Math.Clamp(Math.Floor(lane.Left-6),1,HistoryScoreboard.Width);
            box.MaxHeight = double.PositiveInfinity;
            frame.Width = Math.Max(124,width);
            box.Width = width;
        }
        _details.Measure(infinite);
        double w = _details.DesiredSize.Width, h = _details.DesiredSize.Height;
        double above = y, below = gh-anchor.Bottom, left = x, right = gw-anchor.Right;
        bool vertical = _tools != null || history || (!watch && Math.Max(above,below)>=h) || Math.Max(left,right)<w;
        if (vertical)
        {
            if (history && h > Math.Max(above,below) && _details is Viewbox fit)
            {
                fit.Width = Math.Max(1,w*Math.Max(above,below)/h);
                fit.Measure(infinite);
                w=fit.DesiredSize.Width; h=fit.DesiredSize.Height;
            }
            x = Math.Clamp(x,0,Math.Max(0,gw-w));
            if (history && x < lane.Left) x = Math.Max(0,Math.Min(x,lane.Left-w));
            bool down = below >= above;
            double gap = Math.Max(anchor.Left-x, x+w-anchor.Right);
            if (_tools != null && gap < (_positionKey == "history" ? 68 : 174)) h += 58;
            y = down ? anchor.Bottom : above-h;
        }
        else
        {
            bool openRight = right >= left;
            x = openRight ? anchor.Right : anchor.Left-w;
            y = Math.Clamp(anchor.Top,0,Math.Max(0,gh-h));
        }
        var origin = Join(anchor,new Rect(x,y,w,h));
        MoveTo(gx+origin.X,gy+origin.Y);
    }
}
