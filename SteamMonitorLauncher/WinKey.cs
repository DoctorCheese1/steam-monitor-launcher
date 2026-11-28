using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Swallows the left/right Windows keys while a detected game window has focus,
// so the Start menu and Win+ shortcuts cannot pull you out of a game.
// Uses a per-user low-level keyboard hook: no administrator rights needed.
public static class WinKeyBlocker {
    const int WH_KEYBOARD_LL=13,WM_KEYDOWN=0x100,WM_SYSKEYDOWN=0x104;
    const uint VK_LWIN=0x5B,VK_RWIN=0x5C;
    delegate IntPtr HookProc(int code,IntPtr wParam,IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT{public uint vkCode,scanCode,flags,time;public IntPtr extra;}
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,HookProc proc,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

    static readonly HookProc callback=Callback; // kept referenced so the GC never collects it
    static IntPtr hook=IntPtr.Zero;
    static HashSet<uint> gamePids=new HashSet<uint>();
    // 0 = idle, 1 = key-down was swallowed (swallow its key-up), 2 = key-down passed through (pass its key-up)
    static int leftState,rightState;
    public static int BlockedCount;
    public static bool Active{get{return hook!=IntPtr.Zero;}}

    public static string Start(){
        if(hook!=IntPtr.Zero)return null;
        hook=SetWindowsHookEx(WH_KEYBOARD_LL,callback,GetModuleHandle(null),0);
        return hook==IntPtr.Zero?"Windows key blocker could not start (error "+Marshal.GetLastWin32Error()+")":null;
    }
    public static void Stop(){if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}leftState=rightState=0;}
    public static void SetGames(IEnumerable<uint> pids){gamePids=new HashSet<uint>(pids.Where(p=>p!=0));}
    public static bool GameFocused(){
        var set=gamePids;if(set.Count==0)return false;
        uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return pid!=0&&set.Contains(pid);
    }
    static IntPtr Callback(int code,IntPtr wParam,IntPtr lParam){
        try{
            if(code>=0){
                var k=(KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam,typeof(KBDLLHOOKSTRUCT));
                if(k.vkCode==VK_LWIN||k.vkCode==VK_RWIN){
                    bool left=k.vkCode==VK_LWIN;int msg=wParam.ToInt32();bool down=msg==WM_KEYDOWN||msg==WM_SYSKEYDOWN;
                    int state=left?leftState:rightState;
                    if(down){
                        if(state==0){state=GameFocused()?1:2;if(state==1)BlockedCount++;}
                        if(left)leftState=state;else rightState=state;
                        if(state==1)return (IntPtr)1;
                    }else{
                        if(left)leftState=0;else rightState=0;
                        if(state==1)return (IntPtr)1;
                    }
                }
            }
        }catch{}
        return CallNextHookEx(hook,code,wParam,lParam);
    }
}

public partial class Launcher {
    SettingToggle winKey=new SettingToggle();ToolStripMenuItem winKeyMenu;
    void BuildWinKeyToggle(TableLayoutPanel left){
        winKey.Text="Block Windows key in games";winKey.Description="Stops the Start menu mid-game. Excluded games are skipped.";winKey.Checked=settings.BlockWindowsKey;
        winKey.CheckedChanged+=delegate{if(!loading)SetWinKeyBlock(winKey.Checked);};AddRow(left,winKey,SizeType.Absolute,76);
    }
    ToolStripMenuItem BuildWinKeyMenu(){winKeyMenu=new ToolStripMenuItem("Block Windows key in games",null,delegate{SetWinKeyBlock(!settings.BlockWindowsKey);}){Checked=settings.BlockWindowsKey};return winKeyMenu;}
    void SetWinKeyBlock(bool on){settings.BlockWindowsKey=on;Save();ApplyWinKeyBlock();Say(on?"Windows key is blocked while a detected game has focus.":"Windows key blocking turned off.");}
    void ApplyWinKeyBlock(){
        loading=true;winKey.Checked=settings.BlockWindowsKey;loading=false;if(winKeyMenu!=null)winKeyMenu.Checked=settings.BlockWindowsKey;
        if(settings.BlockWindowsKey){string error=WinKeyBlocker.Start();if(error!=null){Diagnostics.Write(error);Say(error);}}else WinKeyBlocker.Stop();
    }
}
