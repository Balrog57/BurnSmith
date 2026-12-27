using System.IO;

internal static class PsdSample
{
    internal static string Create(string folder,int compression=0)
    {
        using var ms=new MemoryStream();
        void I(int i) { ms.WriteByte((byte)(i>>24)); ms.WriteByte((byte)(i>>16)); S(i); }
        void S(int i) { ms.WriteByte((byte)(i>>8)); ms.WriteByte((byte)i); }
        void Stamp(long pos) { long e=ms.Position; ms.Position=pos; I((int)(e-pos-4)); ms.Position=e; }
        ms.Write("8BPS"u8); S(1); ms.Write(new byte[6]); S(3); I(54); I(96); S(8); S(3); I(0); I(0);
        long section=ms.Position; I(0); long layers=ms.Position; I(0); S(3);
        byte[] Plane(byte[] data)
        {
            if (compression==0) return data;
            using var packed=new MemoryStream();
            using (var z=new System.IO.Compression.ZLibStream(packed,System.IO.Compression.CompressionLevel.Fastest,true)) z.Write(data);
            return packed.ToArray();
        }
        byte[] plane=Plane(compression==3 ? [255,0,255,0] : [255,255,255,255]);
        foreach(var kind in new[]{3,0,1})
        {
            I(5);I(10);I(7);I(12);
            S(kind==0?3:0);
            if(kind==0) for(int i=0;i<3;i++){ S(i);I(2+plane.Length); }
            ms.Write("8BIMnorm"u8);ms.Write([255,0,0,0]);I(kind==0 ? 12 : 28);
            I(0);I(0);ms.Write([1,(byte)(kind==0?'A':'G'),0,0]);
            if(kind!=0){ ms.Write("8BIMlsct"u8);I(4);I(kind); }
        }
        for(int i=0;i<3;i++){S(compression);ms.Write(plane);}
        Stamp(layers);I(0);Stamp(section);S(compression);ms.Write(Plane(new byte[96*54*3]));
        var file=Path.Combine(folder,"test.psd");
        File.WriteAllBytes(file,ms.ToArray());
        return file;
    }
}
