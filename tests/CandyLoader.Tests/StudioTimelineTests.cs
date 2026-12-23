using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class StudioTimelineTests
{
    private static PlinkoNet.Result Make(string path, int bet = 100)
    {
        int slot = PlinkoNet.SlotOf(path);
        return new PlinkoNet.Result(bet,path,slot,PlinkoNet.Win(bet,slot),Guid.NewGuid());
    }

    [Fact]
    public void All_paths_touch_the_correct_pins_and_finish_at_the_existing_multiplier()
    {
        Assert.Equal(12, PlinkoNet.Rows);
        Assert.Equal(3, PlinkoRound.FallSeconds);
        Assert.Equal(new[]{2000,500,200,140,110,90,50,90,110,140,200,500,2000}, PlinkoNet.Multipliers);
        for (int mask=0; mask<4096; mask++)
        {
            string path=new(Enumerable.Range(0,12).Select(i=>(mask & (1<<i))!=0?'R':'L').ToArray());
            for(int pin=1; pin<=12; pin++)
            {
                var (x,y)=StudioTimeline.Marble(path,pin/13d);
                Assert.Equal(978+58*StudioTimeline.PinX(path,pin), x, 3);
                Assert.Equal(244+(pin-1)*38, y);
            }
            var (lastX,lastY)=StudioTimeline.Marble(path,1);
            Assert.Equal(978+58*(PlinkoNet.SlotOf(path)-6),lastX);
            Assert.Equal(704,lastY);
        }
    }

    [Theory]
    [InlineData("LRRLLRLLRRRL",100, false)]
    [InlineData("RRLRRRLRRRRL",200,true)]
    [InlineData("RRRRLLLLLLLL",1,false)]
    public void Cues_fire_once_even_when_OnGUI_is_repeated(string path,int stake,bool lifted)
    {
        var anim=new StudioTimeline();
        var cues=new List<string>();
        var result=Make(path,stake);
        void Play(string id,float pan) { cues.Add(id); Assert.InRange(pan,-1f,1f); }
        for(int frame=0;frame<=180;frame++)
            for(int pass=0;pass<4;pass++)anim.Advance(result,frame==180,frame/180d,frame/60d,Play);
        Assert.Equal("launch", cues.First());
        Assert.Equal(12,cues.Count(id=>id.StartsWith("peg")));
        Assert.Equal(1,cues.Count(id=>id=="land"));
        Assert.Equal(lifted?1:0,cues.Count(id=>id=="lift"));
        Assert.Equal(lifted?15:14,cues.Count);
        Assert.Same(result,anim.Last);
        Assert.Equal(3d,anim.HitTime);
    }

    [Fact]
    public void Opening_an_old_result_does_not_play_a_second_fanfare()
    {
        var anim = new StudioTimeline();
        var win = Make("RRRRRRRRRRRR");
        anim.Reset(win);
        anim.Advance(win,true,1,50,(_,_)=>throw new Exception("replayed"));
        Assert.Same(win,anim.Last);
        Assert.True(double.IsNegativeInfinity(anim.HitTime));
        anim.Reset();
        Assert.Null(anim.Last);
    }

    [Fact]
    public void Frame_skip_is_bounded_and_a_new_round_starts_fresh()
    {
        var anim=new StudioTimeline();
        var cues=new List<string>();
        void Play(string id,float _) => cues.Add(id);
        var first=Make("RLRLRLRLRLRL");
        anim.Advance(null,false,0,0,Play);
        anim.Advance(first,false,.80,2.4,Play);
        anim.Advance(first,false,.75,2.41,Play);
        Assert.StartsWith("peg",Assert.Single(cues));
        var second=Make(first.Path);
        anim.Advance(second,false,0,3,Play);
        Assert.Equal(new[]{"launch"},cues.Skip(1));
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(5, 110)]
    [InlineData(10, 150)]
    public void Audio_lead_uses_real_milliseconds_and_never_advances_the_result(int count,int ms)
    {
        int saved = StudioTimeline.LeadMs;
        try
        {
            StudioTimeline.LeadMs = ms;
            var anim = new StudioTimeline();
            var result = PlinkoNet.Result.FromPaths(10,Guid.NewGuid(),Enumerable.Repeat("RRRRRRRRRRRR",count).ToArray());
            var cues = new List<(string Name,float Pan)>();
            double duration = PlinkoRound.Duration(count);
            void Frame(double seconds,bool landed = false)
            {
                for (int pass=0;pass<3;pass++)
                    anim.Advance(result,landed,seconds/duration,seconds,(name,pan)=>cues.Add((name,pan)));
            }
            Frame(0);
            Assert.Equal("launch",Assert.Single(cues).Name);
            // Changing the local slider during a drop must not move its audio clock.
            StudioTimeline.LeadMs = 0;
            for (int i=1;i<=12+count;i++)
            {
                double contact = i<=12 ? i*3d/13 : 3+(i-13)*.18;
                double due = contact-ms/1000d;
                Frame(due-.0001);
                Assert.Equal(i,cues.Count);
                Frame(due);
                Assert.Equal(i+1,cues.Count);
                if (i<12+count) Assert.StartsWith("peg",cues[^1].Name);
                else Assert.Equal("land",cues[^1].Name);
                if (i>12) Assert.Equal(0f,cues[^1].Pan);
                Assert.Null(anim.Last);
                Assert.True(double.IsNegativeInfinity(anim.HitTime));
            }
            Frame(duration-.001);
            Assert.DoesNotContain(cues,e=>e.Name=="lift");
            Frame(duration,true);
            Assert.Same(result,anim.Last);
            Assert.Equal(duration,anim.HitTime);
            Assert.Single(cues,e=>e.Name=="land");
            Assert.Single(cues,e=>e.Name=="lift");
            anim.Reset(result);
            anim.Advance(result,true,1,20,(_,_)=>throw new Exception("impact was replayed"));
        }
        finally { StudioTimeline.LeadMs = saved; }
    }

    [Fact]
    public void Local_lead_clamps_skips_missed_cues_and_reset_keeps_local_preference()
    {
        int saved = StudioTimeline.LeadMs;
        try
        {
            Assert.Equal(0,saved);
            StudioTimeline.LeadMs = int.MaxValue;
            Assert.Equal(150,StudioTimeline.LeadMs);
            var anim = new StudioTimeline();
            var loss = Make("RLRLRLRLRLRL");
            var cues = new List<string>();
            void Play(string name,float pan) => cues.Add(name);
            anim.Advance(loss,false,.05,.15,Play);
            Assert.StartsWith("peg",Assert.Single(cues));
            anim.Advance(loss,false,.96,2.88,Play);
            anim.Advance(loss,false,.8,2.89,Play);
            anim.Advance(loss,true,1,3,Play);
            Assert.Equal(2,cues.Count);
            Assert.Equal("land",cues[1]);
            Assert.Same(loss,anim.Last);
            anim.Reset();
            Assert.Equal(150,StudioTimeline.LeadMs);
            var next = Make("RRRRRRRRRRRR");
            anim.Advance(next,false,0,4,Play);
            anim.Advance(next,true,1,7,Play);
            Assert.Equal(new[]{"launch","land","lift"},cues.Skip(2));
            StudioTimeline.LeadMs = -1;
            Assert.Equal(0,StudioTimeline.LeadMs);
            var last = Make("RRLRRRLRRRRL");
            anim.Advance(last,false,.999,10,Play);
            Assert.StartsWith("peg",cues[^1]);
            anim.Advance(last,true,1,10.01,Play);
            Assert.Equal(new[]{"land","lift"},cues.TakeLast(2));
        }
        finally { StudioTimeline.LeadMs = saved; }
    }
}
