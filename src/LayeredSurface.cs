using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// A premultiplied alpha surface avoids the binary clipping of a window Region.
static class LayeredSurface {
    [StructLayout(LayoutKind.Sequential)] struct NativePoint {public int X,Y;public NativePoint(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] struct NativeSize {public int Width,Height;}
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte Operation,Flags,Alpha,Format;}
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo {
        public uint Size;public int Width,Height;public ushort Planes,BitCount;
        public uint Compression,SizeImage;public int XPels,YPels;public uint ColorsUsed,ColorsImportant;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref NativePoint destination,ref NativeSize size,IntPtr source,ref NativePoint origin,uint key,ref Blend blend,uint flags);
    [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll",SetLastError=true)] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    internal static void Present(IntPtr window,Point location,Bitmap frame){
        IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bitmap=IntPtr.Zero,old=IntPtr.Zero;
        if(dc==IntPtr.Zero)throw new Win32Exception();
        try{
            var info=new BitmapInfo {Size=(uint)Marshal.SizeOf(typeof(BitmapInfo)),Width=frame.Width,Height=-frame.Height,Planes=1,BitCount=32};
            IntPtr bits;bitmap=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
            if(bitmap==IntPtr.Zero)throw new Win32Exception();
            var data=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try{
                var row=new byte[frame.Width*4];
                for(int y=0;y<frame.Height;y++){
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    Marshal.Copy(row,0,IntPtr.Add(bits,y*row.Length),row.Length);
                }
            }finally{frame.UnlockBits(data);}
            old=SelectObject(dc,bitmap);
            var destination=new NativePoint(location.X,location.Y);var origin=new NativePoint(0,0);
            var size=new NativeSize {Width=frame.Width,Height=frame.Height};
            var blend=new Blend {Alpha=255,Format=1};
            if(!UpdateLayeredWindow(window,IntPtr.Zero,ref destination,ref size,dc,ref origin,0,ref blend,2))throw new Win32Exception();
        }finally{
            if(old!=IntPtr.Zero)SelectObject(dc,old);
            if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
}
