# Roda um programa numa área de trabalho invisível, em prioridade baixa e com tempo máximo: as janelas de teste não aparecem na tela.
#   tools\Rodar-Escondido.ps1 150 "C:\...\HexaDraw.exe --selftest C:\...\pasta"   (código 124 = passou do tempo)
param([int]$Sec,[string]$Cmd)
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class Hid{
[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]public struct SI{public int cb;public string r,desk,title;public int x,y,xs,ys,xc,yc,fa,fl;public short sw,r2;public IntPtr r3,i,o,e;}
[StructLayout(LayoutKind.Sequential)]public struct PI{public IntPtr p,t;public int pid,tid;}
[DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktop(string n,IntPtr a,IntPtr b,int f,uint acc,IntPtr s);
[DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string a,string c,IntPtr x,IntPtr y,bool inh,uint fl,IntPtr env,string d,ref SI si,out PI pi);
[DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr h,uint ms);
[DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr h,uint c);
[DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr h,out uint c);
public static int Run(string cmd,int sec){var d=CreateDesktop("HexaTeste",IntPtr.Zero,IntPtr.Zero,0,0x10000000,IntPtr.Zero);if(d==IntPtr.Zero)return -2;
var si=new SI();si.cb=Marshal.SizeOf(typeof(SI));si.desk="HexaTeste";PI pi;if(!CreateProcess(null,cmd,IntPtr.Zero,IntPtr.Zero,false,0x4000,IntPtr.Zero,null,ref si,out pi))return -3;
if(WaitForSingleObject(pi.p,(uint)sec*1000)!=0){TerminateProcess(pi.p,9);return 124;}uint c;GetExitCodeProcess(pi.p,out c);return (int)c;}}
"@
exit [Hid]::Run($Cmd,$Sec)
