using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using BurnSmith.Core.Menu;

namespace BurnSmith.Core;

internal static class DiscButtonArt
{
    static BitmapSource Decode(byte[] data) => new FormatConvertedBitmap(
        BitmapFrame.Create(new MemoryStream(data),BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad),PixelFormats.Pbgra32,null,0);

    static byte[] Draw(int w,int h,bool jpeg,Action<DrawingContext> paint)
    {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()) paint(dc);
        var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        target.Render(v);
        BitmapEncoder encoder=jpeg ? new JpegBitmapEncoder { QualityLevel=97 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var buffer=new MemoryStream();
        encoder.Save(buffer);
        return buffer.ToArray();
    }

    public static (byte[] Page,byte[] Highlight) Render(byte[] page,byte[] highlight,Box old,Box next,string? caption,string ink)
    {
        var image=Decode(page);
        int w=image.PixelWidth,h=image.PixelHeight;
        if(old.X<0 || old.Y<0 || old.W<=0 || old.H<=0 || old.X>w-old.W || old.Y>h-old.H)
            throw new InvalidDataException("Le bouton dépasse le fond.");
        var pixels=new byte[w*h*4];
        image.CopyPixels(pixels,w*4,0);
        // Flattened pages have no hidden background. Interpolate the two adjacent scan lines.
        for(int y=0;y<old.H;y++)
        for(int x=old.X*4;x<(old.X+old.W)*4;x++)
        {
            var upper=pixels[Math.Max(0,old.Y-1)*w*4+x];
            var lower=pixels[Math.Min(h-1,old.Y+old.H)*w*4+x];
            pixels[(old.Y+y)*w*4+x]=(byte)((upper*(old.H-y)+lower*(y+1))/(old.H+1));
        }
        var back=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
        var rect=new Rect(next.X,next.Y,next.W,next.H);
        bool rename=!string.IsNullOrWhiteSpace(caption);
        var bg=Draw(w,h,page[0]==255,dc=>{
            dc.DrawImage(back,new Rect(0,0,w,h));
            if(!rename)
                dc.DrawImage(new CroppedBitmap(image,new Int32Rect(old.X,old.Y,old.W,old.H)),rect);
            else
            {
                var text=new FormattedText(caption!,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),Math.Min(56,next.H*.44),new SolidColorBrush((Color)ColorConverter.ConvertFromString(ink)),1)
                    { MaxTextWidth=next.W-8,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis };
                var at=new Point(rect.X+(rect.Width-text.Width)/2,rect.Y+(rect.Height-text.Height)/2);
                dc.DrawGeometry(Brushes.Black,new Pen(Brushes.Black,3),text.BuildGeometry(at));
                dc.DrawText(text,at);
            }
        });
        var hl=Draw(next.W,next.H,false,dc=>{
            if(rename) dc.DrawRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(ink)),null,new Rect(8,next.H-9,next.W-16,5));
            else dc.DrawImage(Decode(highlight),new Rect(0,0,next.W,next.H));
        });
        return (bg,hl);
    }
}
