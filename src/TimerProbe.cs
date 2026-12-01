using System;
using GameBoost;
class TimerProbe {
    static int Main(string[] args) {
        try {
            var session=NativeTimeSession.Read(args[0]);
            var state=TotalTimePause.ReadStatus(session);
            Console.WriteLine("RemainingSeconds="+state.RemainingSeconds+"; ServerTime="+state.ServerTime);
            if(args.Length>1 && args[1]=="--confirm-paused") {
                if(!state.Paused) throw new Exception("Timer is running; no pause request was sent by this read-only check.");
                System.Threading.Thread.Sleep(2500);
                var second=TotalTimePause.ReadStatus(session);
                if(!TotalTimePause.IsPauseConfirmed(state,second,state.AccountFingerprint)) throw new Exception("Paused flag and stable balance were not both confirmed.");
                Console.WriteLine("CONFIRMED server balance stable: "+state.RemainingSeconds+" -> "+second.RemainingSeconds+" seconds; server interval="+(second.ServerTime-state.ServerTime));
            }
            Console.WriteLine("TimerPaused="+state.Paused+"; ActiveGame="+GameExitSupervisor.ActiveGame(args[0]));
            return state.Paused?0:2;
        } catch(Exception e) { Console.Error.WriteLine((e.InnerException??e).Message); return 1; }
    }
}
