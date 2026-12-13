using System;
using static System.MathF;

namespace SmartStock;

// Draw in design units measured from the top left. Unity reads rows from the bottom up.
internal static class PaperArt
{
    private static readonly int[] Cloth = { 0xe96354, 0x2bb99a, 0x90989e, 0x965fad, 0xcd984f, 0x86b747, 0x557ecc };

    public static byte[] Paint(string key, int width, int height)
    {
        var (w,h,color) = key switch
        {
            "sheet" => (406,520,0xfcf8ed), "header" => (336,50,0x435d7f),
            "button" => (294,43,0x2e6a68), "tape" => (72,22,0xf3cf82),
            "coin" => (21,21,0xf3bd40),
            _ when key.Length == 5 && key.StartsWith("book", StringComparison.Ordinal)
                && key[4] >= '0' && key[4] <= '6' => (24,30,Cloth[key[4]-'0']),
            _ => throw new ArgumentException("Unknown drawing", nameof(key))
        };
        float sx = (float)w / width, sy = (float)h / height, aa = Max(sx,sy);
        var pixels = new byte[checked(width * height * 4)];
        bool sheet = key == "sheet", tape = key == "tape", button = key == "button";
        var top = new float[width];
        var bottom = new float[width];
        for (int i = 0; i < width; ++i)
        {
            top[i] = Edge(i * sx,13) * (tape ? .23f : 1);
            bottom[i] = Edge(i * sx,47) * (tape ? .23f : 1);
        }
        for (int j = 0; j < height; ++j)
        {
            float y = (j + .5f) * sy;
            float l = Edge(y,21), r = Edge(y,71);
            if (tape)
            {
                // Ragged serrations on the torn ends.
                l = .3f + Abs(y % 3.4f - 1.7f) + Noise(10,j)*.45f;
                r = .3f + Abs(y % 3.6f - 1.8f) + Noise(20,j)*.45f;
            }
            int offset = (height - j - 1) * width * 4;
            for (int i = 0; i < width; ++i)
            {
                float x = (i + .5f) * sx;
                float grain = Noise(i,j);
                var ink = new Pigment(color);
                float d;
                if (key[0] == 'b' && !button)
                    d = Book(ref ink, key[4]-'0', x, y, aa);
                else if (key == "coin")
                    d = Coin(ref ink, x - 10.5f, y - 10.5f, aa);
                else
                {
                    float left = x - l, right = w - x - r, up = y - top[i], down = h - y - bottom[i];
                    d = Min(Min(left,right),Min(up,down));
                    // Hand-cut corners. A few shallow facets keep the silhouette irregular.
                    if (!tape)
                    {
                        d = Min(d, .72f * Min(left+up-4, right+up-6));
                        d = Min(d, .72f * Min(left+down-7, right+down-(sheet ? 23 : 3)));
                    }
                    float wash = Noise(i/4,j/3)*2.5f + Noise(i/16,j/12)*1.2f;
                    if (sheet)
                    {
                        ink.Tint(0xd3b992, .13f * Clamp(1-d/26) + .31f * Clamp(1-d/2));
                        ink.Light(wash * .45f);
                        if (right < 31 && down < 31)
                        {
                            float fold = Min(23-right-.04f*down, 23-down+.025f*right);
                            ink.Tint(0x86694c,.36f * Clamp(1+fold/5));
                            ink.Tint(0xe7d9bd,Clamp(.5f+fold/aa));
                            ink.Tint(0xfffefa,.88f * Clamp(fold/8));
                        }
                    }
                    else if (tape)
                    {
                        ink.Tint(0xffe9bb, .18f + .09f*Sin(1.6f*x + .18f*y));
                        ink.Light(wash + 4*Noise(1,j));
                    }
                    else
                    {
                        ink.Light(wash + Noise(i/45,j/2)*2 + 3*Sin(.035f*x+.11f*y));
                        ink.Tint(0xfff7e4, .25f * Clamp(1-d/1.7f));
                        ink.Tint(0x112e37, .2f * Clamp(1-down/4));
                    }
                }
                ink.Light(grain * (sheet ? 4.2f : 8.5f));
                float alpha = Clamp(.5f + d/aa);
                if (tape) alpha *= .73f + .06f*grain;
                ink.Write(pixels,offset + 4*i,alpha);
            }
        }
        return pixels;
    }

    private static float Edge(float p, int seed) =>
        1.48f + .52f*Sin(p*.046f+seed) + .33f*Sin(p*.107f+seed*2) +
        .22f*Sin(p*.31f+seed*.2f) + .18f*Noise(seed,(int)(p*1.8f));

    private static float Noise(int x, int y)
    {
        unchecked
        {
            uint value = (uint)x*0x9e3779b1u ^ (uint)y*0x85ebca6bu;
            value = (value ^ (value >> 16))*0x7feb352du;
            value = (value ^ (value >> 15))*0x846ca68bu;
            return (value >> 16) * (2f/65535) - 1;
        }
    }

    private static float Coin(ref Pigment ink, float x, float y, float aa)
    {
        float radius = Length(x,y*1.01f);
        float d = 9.85f - radius + .24f*Sin(x + y*.6f);
        ink.Tint(0xca8022, Clamp(1.4f-d*.9f));
        ink.Tint(0xffeb91, Clamp(1-Abs(radius-8.2f)*.8f));
        ink.Tint(0xcd8324, Clamp(1-Abs(radius-6.3f)*.93f));
        ink.Light(-y*2-x);
        ink.Tint(0xfff4bb, Clamp(.5f+(4-Abs(x+.14f*y)*1.4f-Abs(y))/aa));
        return d;
    }

    private static float Book(ref Pigment ink, int id, float x, float y, float aa)
    {
        float l = x-.95f-.015f*y, r = 23-x+.12f*Sin(y*.5f);
        float up = y-.55f-.05f*(23-x), down = 29.4f-y-.025f*(23-x);
        float d = Min(Min(l,r),Min(up,down));
        d = Min(d, .7f*Min(Min(l+up-2,l+down-1.8f),Min(r+up-1,r+down-1)));
        ink.Tint(0x20324a, .17f*Clamp(5-l));
        ink.Tint(0x142543, .19f*Clamp(1-Abs(4.8f-l)));
        ink.Tint(0xfff9e9, .23f*Clamp(1-Abs(l-2.8f)));
        ink.Tint(0xfff9e9, Clamp(Min(Min(l-1.8f,r-.95f),1.45f-Abs(up-1.9f))/.75f));
        ink.Tint(0x352d41, .25f*Clamp(1-Abs(up-3.4f)));
        ink.Tint(0xfffdf5, Clamp((1.35f-d)/aa));
        float u = x-13.5f, v = y-16.8f-.035f*(12-x);
        float stroke = Emblem(id,u,v);
        ink.Tint(0xfffdf1,Clamp(.5f+stroke/aa));
        return d;
    }

    // Signed distances to the little ink drawings on the covers.
    private static float Emblem(int id, float x, float y)
    {
        switch (id)
        {
            case 0: // magnifying glass
                return Max(.91f-Abs(Length(x+1.25f,y+1.25f)-4),1-Line(x,y,1.5f,1.5f,5.4f,5.5f));
            case 1: // heart
                return Max(3.4f-Length(Abs(x)-2.65f,y+1.75f),Min(y+1.8f,5.65f-Abs(x)*1.12f-y));
            case 2: // sunburst
                float ray = Min(Abs(x),Abs(y));
                ray = Min(ray,.707f*Abs(Abs(x)-Abs(y)));
                float radius = Length(x,y);
                return Max(2.9f-radius, Min(.78f-ray,1.26f-Abs(radius-5.45f)));
            case 3: // four-pointed stars
                return Max(6.7f-Abs(x+.9f)*1.24f-Abs(y-.8f),
                    2.6f-Abs(x-4.25f)-Abs(y+4.6f));
            case 4: // classical portico
                float roof = Min(y+6.65f-Abs(x)*.52f,-2.7f-y);
                float pillars = Min(2.8f-Abs(y-.9f),.88f-Min(Abs(x),Abs(Abs(x)-4)));
                return Max(roof,Max(pillars,Min(5.9f-Abs(x),.95f-Abs(y-5))));
            case 5: // smiling face
                float smile = Min(1-Abs(Length(x,y)-5.3f),y-.55f);
                return Max(smile,1.37f-Length(Abs(x)-2.85f,(y+2.45f)*.81f));
            default: // sailboat
                float hull = Min(1.68f-Abs(y-3.72f),8.6f-y-Abs(x));
                float sail = Min(1-y, Min(Abs(x)-.58f,y+6.8f-Abs(x)*1.26f));
                return Max(hull,sail);
        }
    }

    private static float Line(float x, float y, float ax, float ay, float bx, float by)
    {
        float u = bx-ax, v = by-ay;
        float t = Clamp(((x-ax)*u+(y-ay)*v)/(u*u+v*v));
        return Length(x-ax-u*t,y-ay-v*t);
    }
    private static float Clamp(float v) => Min(1,Max(0,v));
    private static float Length(float x, float y) => Sqrt(x*x+y*y);

    private struct Pigment
    {
        private float r,g,b;
        public Pigment(int rgb) { r = rgb>>16; g = (rgb>>8)&255; b = rgb&255; }
        public void Light(float amount) { r += amount; g += amount; b += amount; }
        public void Tint(int rgb, float amount)
        {
            r += ((rgb>>16)-r)*amount;
            g += (((rgb>>8)&255)-g)*amount;
            b += ((rgb&255)-b)*amount;
        }
        public void Write(byte[] target, int at, float alpha)
        {
            target[at] = (byte)Math.Clamp(r+.5f,0,255);
            target[at+1] = (byte)Math.Clamp(g+.5f,0,255);
            target[at+2] = (byte)Math.Clamp(b+.5f,0,255);
            target[at+3] = (byte)(255*alpha+.5f);
        }
    }
}
