// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconMaker {
    static void Main(string[] args){
        int[] sizes={16,24,32,48,64,128,256};
        using(var stream=File.Create(args[0]))using(var output=new BinaryWriter(stream)){
            output.Write((short)0);output.Write((short)1);output.Write((short)sizes.Length);
            int n=6+16*sizes.Length;
            using(var images=new MemoryStream()){
                foreach(int size in sizes){
                    using(var bmp=new Bitmap(size,size))
                    using(var g=Graphics.FromImage(bmp)){
                        g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/64f,size/64f);
                        var box=new GraphicsPath();
                        box.AddArc(2,2,26,26,180,90);box.AddArc(36,2,26,26,270,90);
                        box.AddArc(36,36,26,26,0,90);box.AddArc(2,36,26,26,90,90);box.CloseFigure();
                        using(var fill=new LinearGradientBrush(new Rectangle(0,0,64,64),Color.FromArgb(14,35,57),Color.FromArgb(21,94,105),65f))
                            g.FillPath(fill,box);
                        g.SetClip(box);
                        using(var track=new Pen(Color.FromArgb(148,237,216),3.7f))g.DrawBezier(track,1,62,18,26,34,52,66,0);
                        var star=new GraphicsPath();
                        star.AddBezier(29,7,31,18,34,22,45,24);star.AddBezier(45,24,35,25,31,29,29,40);
                        star.AddBezier(29,40,28,29,24,26,13,24);star.AddBezier(13,24,24,22,28,18,29,7);
                        g.FillPath(Brushes.White,star);g.FillEllipse(Brushes.Wheat,44,40,7,7);
                        long prev=images.Length;
                        using(var bytes=new MemoryStream()){bmp.Save(bytes,ImageFormat.Png);bytes.WriteTo(images);}
                        output.Write((byte)size);output.Write((byte)size);output.Write((ushort)0);
                        output.Write((ushort)1);output.Write((ushort)32);
                        output.Write((int)(images.Length-prev));output.Write((int)(n+prev));
                    }
                }
                images.WriteTo(stream);
            }
        }
    }
}
