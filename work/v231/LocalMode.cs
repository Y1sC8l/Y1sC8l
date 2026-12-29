using System;
using System.Diagnostics;
using System.Threading;

namespace ShiBiao {
static class LocalMode {
    static bool set;
    internal static void Apply() {
        if(set)return;
        using(var p=Process.GetCurrentProcess()){
            long allowed=p.ProcessorAffinity.ToInt64();
            long one=allowed&(-allowed);
            if(one==0)throw new InvalidOperationException("无法启用低负载模式。");
            p.ProcessorAffinity=new IntPtr(one);
            if(p.ProcessorAffinity.ToInt64()!=one)throw new InvalidOperationException("无法限制识别线程，请重启程序。");
            try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
            set=true;
        }
    }
}
}
