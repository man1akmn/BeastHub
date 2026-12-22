using System.Buffers.Binary;
using System.Net.Http;
using System.Windows.Media.Imaging;

[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("BeastHub.Smoke")]

namespace BeastHub.App;

// Only catalog keys are used for cache names and requests. Device-supplied
// strings, serial numbers and Windows paths stay on the PC.
internal sealed class DeviceArtwork(string folder)
{
    const int MaxBytes=4*1024*1024;
    static readonly HttpClient Client=new(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
        { Timeout=TimeSpan.FromSeconds(6), MaxResponseContentBufferSize=MaxBytes };

    static IEnumerable<string> Sources(string key)
    {
        const string logi="https://resource.logitechg.com/w_720,f_png/content/dam/gaming/en/products/";
        if(key=="superstrike")
            yield return logi+"pro-x2-superstrike-pdp/2026/pro-x2-superstrike-profile-angle-gallery-4.png";
        else if(key=="superlight2")
            yield return logi+"pro-x-superlight-2/gallery-1-pro-x-superlight-2-gaming-mouse-white.png";
        else
        {
            string root=$"https://gm.wlmouse.gg/Config/{key}/";
            yield return root+"Colors/1.png";
            yield return root+(key=="WLX_EID"?"Device_255.png":"Device.png");
        }
    }

    public async Task<BitmapSource?> Load(MouseIdentity device,bool online,CancellationToken cancel)
    {
        if(device.Artwork is not string key || !System.Text.RegularExpressions.Regex.IsMatch(key,@"\A[a-zA-Z0-9_]{1,32}\z")) return null;
        var path=Path.Combine(folder,key+".png");
        try
        {
            if(new FileInfo(path) is { Exists:true, Length: <= MaxBytes })
                return Decode(await File.ReadAllBytesAsync(path,cancel),false);
        }
        catch(Exception e) when (e is not OperationCanceledException) { }
        if(!online) return null;
        foreach(var url in Sources(key))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                var image=Decode(await Client.GetByteArrayAsync(url,cancel),true);
                try
                {
                    Directory.CreateDirectory(folder);
                    string temp=path+Guid.NewGuid().ToString("N")+".tmp";
                    try
                    {
                        using(var output=File.Create(temp))
                        {
                            var encoder=new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            encoder.Save(output);
                        }
                        File.Move(temp,path,true);
                    }
                    finally { File.Delete(temp); }
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
                return image;
            }
            catch(Exception) when(!cancel.IsCancellationRequested) { }
        }
        return null;
    }

    internal static BitmapSource Decode(byte[] data,bool simplify)
    {
        if(data.Length is < 32 or > MaxBytes || !data.AsSpan(0,8).SequenceEqual(Convert.FromHexString("89504E470D0A1A0A"))
           || !data.AsSpan(12,4).SequenceEqual("IHDR"u8)) throw new InvalidDataException();
        int w=BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)), h=BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20));
        if(w is < 48 or > 2048 || h is < 48 or > 2048) throw new InvalidDataException();
        using var buffer=new MemoryStream(data);
        var frame=new PngBitmapDecoder(buffer,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
        var source=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
        var pixels=new byte[w*h*4];
        source.CopyPixels(pixels,w*4,0);
        int visible=0;
        for(int p=0;p<pixels.Length;p+=4)
        {
            if(pixels[p+3]<32) continue;
            visible++;
            if(!simplify) continue;
            // Keep the original silhouette and quantize luminance to graphite shades.
            int y=(pixels[p]*11+pixels[p+1]*59+pixels[p+2]*30)/100;
            byte tone=(byte)(57+(y/32)*24);
            pixels[p]=(byte)(tone+10);
            pixels[p+1]=(byte)(tone+5);
            pixels[p+2]=tone;
        }
        if(visible<w*h/50) throw new InvalidDataException();
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
        result.Freeze();
        return result;
    }
}
