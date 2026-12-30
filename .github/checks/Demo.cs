// Visual regressions from the Windows renderer. This file only builds into the CI fixture.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

static class Demo
{
    const int Fps = 30;
    const double Dt = 1.0 / Fps;
    static readonly Color Background = Style.Rgb("1D2639");

    static void Idle()
    {
        Directory.CreateDirectory("idle");
        var cats = Acts.Tricks.Select(_ => new Animator()).ToArray();
        float[] facing = { -0.58f, -2.25f, -1.46f, -2.55f };
        using (var scene = new Bitmap(960, 198))
        using (var layer = new Surface(240, 198))
        using (var g = Graphics.FromImage(scene))
        {
            for (int n = 0; n < Fps * 4; n++)
            {
                g.Clear(Background);
                for (int j = 0; j < cats.Length; j++)
                {
                    var a = cats[j]; a.heading = facing[j];
                    if (n == 3) a.play(Acts.Tricks[j]);
                    if (a.finished) a.play(Act.idle);
                    a.step((float)Dt);
                    Still.Live(layer, a, Style.Builtins[j], 1.35f, 31, 22);
                    g.DrawImageUnscaled(layer.bmp, 240*j, 0);
                }
                scene.Save($"idle/{n:000}.png", ImageFormat.Png);
            }
        }
    }

    public static void Render()
    {
        Idle();
        Directory.CreateDirectory("heroes");
        Directory.CreateDirectory("movement");
        var skins = Style.Builtins.Where(s => s.hero != Power.none).ToArray();
        var runners = skins.Select(_ => new Animator { heading = -.77f, gait = 2.5f }).ToArray();
        var powers = skins.Select(_ => new Powers()).ToArray();
        const int w = 384, h = 234;
        const float k = 1.2f;
        using (var sheet = new Bitmap(w*3,h*2))
        using (var pet = new Surface(288,264))
        using (var font = new Font("Segoe UI", 14, FontStyle.Bold))
        using (var g = Graphics.FromImage(sheet))
        {
            for (int n = -30; n < 60; n++)
            {
                g.Clear(Background);
                for (int i = 0; i < skins.Length; i++)
                {
                    var s = skins[i]; var a = runners[i]; var p = powers[i];
                    a.play(Act.run); a.step((float)Dt);
                    p.Step(Dt, s, a.act, new P2(273,151), k, drift:new P2(s.hero == Power.lightning ? -560 : -372,-34));
                    if (n < 0) continue;
                    var state = g.Save();
                    g.TranslateTransform(i%3*w, i/3*h);
                    g.SetClip(new Rectangle(5,5,w-10,h-10));
                    using (var card = new SolidBrush(Style.Rgb("27344B"))) g.FillRectangle(card, 0,0,w,h);
                    p.Draw(g);
                    var frame = Still.Frame(a,s);
                    if (frame.prims.Count > 100) throw new Exception(s.id + " exceeds the shader primitive limit");
                    Still.Live(pet, a, s, k, frame:frame);
                    g.DrawImageUnscaled(pet.bmp, 129, -43);
                    g.DrawString(s.name, font, Brushes.White, 26, 177);
                    g.Restore(state);
                }
                if (n >= 0) sheet.Save($"heroes/{n:000}.png", ImageFormat.Png);
            }
        }

        var area = new DisplayArea(new Rectangle(0,0,w*3,h*2));
        var cat = new Follower { size = 1, toy = Plaything.yarn };
        var skin = Style.FromJson(Style.Builtins.First(s => s.id == "siamese").ToJson());
        skin.accessory = Accessory.santa;
        var menu = new FullScreen(new Settings());
        cat.jump(new P2(365,-245));
        using (var scene = new Bitmap(w*3,h*2))
        using (var layer = new Surface(241,221))
        using (var g = Graphics.FromImage(scene))
        using (var log = new StreamWriter("movement/frames.csv"))
        for (int n = -180; n < 675; n++)
        {
            var mouse = new MouseSample { p = new P2(410,-260) };
            bool hidden = n >= 156 && n < 480;
            if (n >= 480) mouse.p = new P2(540,-230);
            if (n == 480 || n == 105) mouse.leftClicks++;
            if (n == 510) mouse.rightClicks++;
            if (n == 540) mouse.otherClicks++;
            // A final menu button closes the menu, hides the cursor and
            // locks it to the centre even before the button comes back up.
            if (n >= 570) mouse.p = new P2(372,-150);
            if (n >= 594)
            {
                hidden = true;
                mouse.p = new P2(w*1.5,-h);
                mouse.left = n < 597;
                if (n == 594) { mouse.leftClicks = 1; mouse.pressedAt = mouse.p; }
            }
            bool rest = menu.Route(true, hidden, ref mouse, (n+180)*Dt, locked:hidden);
            cat.step(Dt, mouse, rest ? new P2(w*3,-h*2) : (P2?)null);
            if (n < 0) continue;
            g.Clear(Background);
            var rig = Still.Frame(cat.anim,skin);
            var p = area.Fit(new P2(cat.pos.x,-cat.pos.y),1,rig,false);
            int left = (int)Math.Floor(p.x)-120, bottom = (int)Math.Ceiling(p.y)+58;
            Still.Live(layer,cat.anim,skin,1,(float)(left+120-p.x),(float)(p.y+58-bottom),frame:rig);
            g.DrawImageUnscaled(layer.bmp,left,bottom-layer.h);
            if (!hidden)
            {
                int x = (int)mouse.p.x, y = (int)-mouse.p.y;
                g.FillEllipse(Brushes.White,x-4,y-4,9,9); g.FillEllipse(Brushes.Black,x-2,y-2,5,5);
            }
            scene.Save($"movement/{n:000}.png", ImageFormat.Png);
            log.WriteLine($"{n},{cat.anim.act},{(int)p.x},{(int)p.y},{cat.Contact.HasValue}");
        }
    }
}
