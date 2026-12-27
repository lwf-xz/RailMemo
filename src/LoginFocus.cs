// SPDX-License-Identifier: GPL-3.0-only
using System;

// Driver serializes the foreground sampler and the capture thread on this instance.
// A missing foreground is recoverable only between Enter and two post-login frames.
sealed class LoginFocus {
    public const int MissingLimitMs=12000;
    IntPtr bound,seen;
    long began,changed,missing=-1;
    int verifiedRevision=-1;
    string previous;
    public volatile bool Lost;
    public bool Loading {get;private set;}
    public int Changes {get;private set;}
    public bool SawEmpty {get;private set;}
    public bool Missing {get{return missing>=0;}}

    public void Bind(IntPtr handle){bound=seen=handle;}
    public void Begin(long now){
        began=changed=now;
        Loading=true;
    }
    public void Observe(IntPtr handle,long now){
        if(!Loading){
            if(bound!=IntPtr.Zero && handle!=bound)Lost=true;
            return;
        }
        if(handle==seen)return;
        if(handle==IntPtr.Zero)SawEmpty=true;
        seen=handle;changed=now;Changes++;
        previous=null;
    }

    // The driver has independently checked process identity, executable, main window and bounds.
    public bool Ready(long now,IntPtr candidate,bool verified){
        if(missing>=0 && now-missing>=MissingLimitMs)
            throw new OperationCanceledException("登录加载期间，连续 12 秒未确认原游戏在前台，已停止。");
        if(!verified || candidate==IntPtr.Zero || seen!=candidate){
            if(missing<0)missing=now;
            previous=null;verifiedRevision=-1;
            return false;
        }
        if(missing>=0){missing=-1;changed=now;}
        if(!Loading || Lost || now-began<5000 || now-changed<800)return false;
        verifiedRevision=Changes;
        return true;
    }

    // Never combine two frames across even a very brief foreground switch during OCR.
    public bool Confirm(int revision,IntPtr candidate,State state){
        if(!Loading || Lost || Missing || revision!=Changes || verifiedRevision!=revision || candidate!=seen ||
           (state.Page!=Page.World && state.Page!=Page.Monthly && state.Page!=Page.Received &&
            state.Page!=Page.Daily && state.Page!=Page.Index)){
            previous=null;return false;
        }
        verifiedRevision=-1;
        if(previous!=state.Token){previous=state.Token;return false;}
        Bind(candidate);
        Loading=false;
        return true;
    }
}
