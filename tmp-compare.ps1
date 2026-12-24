param([string]$Old, [string]$New)
$ErrorActionPreference='Stop'
trap { $_ | Out-String | Write-Host; $_.Exception.ToString() | Write-Host; exit 1 }
Add-Type -TypeDefinition @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Msi {
 const string D="msi.dll";
 [DllImport(D,CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabaseW(string p, IntPtr m, out uint h);
 [DllImport(D,CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenViewW(uint d,string q,out uint v);
 [DllImport(D)] static extern uint MsiViewExecute(uint v,uint r);
 [DllImport(D)] static extern uint MsiViewFetch(uint v,out uint r);
 [DllImport(D)] static extern uint MsiViewGetColumnInfo(uint v,int i,out uint r);
 [DllImport(D)] static extern uint MsiRecordGetFieldCount(uint r);
 [DllImport(D,CharSet=CharSet.Unicode)] static extern uint MsiRecordGetStringW(uint r,uint f,StringBuilder b,ref uint n);
 [DllImport(D)] static extern uint MsiRecordReadStream(uint r,uint f,byte[] b,ref uint n);
 [DllImport(D)] static extern uint MsiCloseHandle(uint h);
 [DllImport(D,CharSet=CharSet.Unicode)] static extern uint MsiGetSummaryInformationW(uint d,string p,uint c,out uint s);
 [DllImport(D,CharSet=CharSet.Unicode)] static extern uint MsiSummaryInfoGetPropertyW(uint s,uint p,out uint t,out int i,out long ft,StringBuilder b,ref uint n);
 static void C(uint e,string w){ if(e!=0) throw new Exception(w+" error "+e); }
 public static uint Open(string p){ uint h; C(MsiOpenDatabaseW(p,IntPtr.Zero,out h),p); return h; }
 static string S(uint r,uint f){ uint n=0; MsiRecordGetStringW(r,f,new StringBuilder(1),ref n); n++; var b=new StringBuilder((int)n); C(MsiRecordGetStringW(r,f,b,ref n),"string"); return b.ToString(); }
 static byte[] Bytes(uint r,uint f){ var m=new System.IO.MemoryStream(); var b=new byte[65536]; while(true){ uint n=65536; C(MsiRecordReadStream(r,f,b,ref n),"stream"); if(n==0) break; m.Write(b,0,(int)n);} return m.ToArray(); }
 public static string[] Cols(uint d,string q,int k){ uint v,r; C(MsiDatabaseOpenViewW(d,q,out v),q); C(MsiViewGetColumnInfo(v,k,out r),q); var l=new List<string>(); for(uint i=1;i<=MsiRecordGetFieldCount(r);i++) l.Add(S(r,i)); MsiCloseHandle(r); MsiCloseHandle(v); return l.ToArray(); }
 public static string[] Rows(uint d,string q,string save){ var t=Cols(d,q,1); uint v,r; C(MsiDatabaseOpenViewW(d,q,out v),q); C(MsiViewExecute(v,0),q); var l=new List<string>();
  while(MsiViewFetch(v,out r)==0){ var c=new List<string>(); for(uint i=1;i<=t.Length;i++){ if(char.ToLower(t[i-1][0])=='v'){ var b=Bytes(r,i); if(!string.IsNullOrEmpty(save)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(save,S(r,1)),b); c.Add("<"+b.Length+" bytes "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).Substring(0,12)+">"); } else c.Add(S(r,i)); } l.Add(string.Join(" | ",c)); MsiCloseHandle(r);} MsiCloseHandle(v); l.Sort(StringComparer.Ordinal); return l.ToArray(); }
 public static string[] Summary(uint d){ uint s; C(MsiGetSummaryInformationW(d,null,0,out s),"summary"); var l=new List<string>(); for(uint p=1;p<20;p++){ uint t,n=2000; int i; long f; var b=new StringBuilder(2001); MsiSummaryInfoGetPropertyW(s,p,out t,out i,out f,b,ref n); l.Add(p+" = "+(t==30?b.ToString():t==64?DateTime.FromFileTimeUtc(f).ToString("u"):i.ToString())); } MsiCloseHandle(s); return l.ToArray(); }
}
'@
function Dump($path){
  $db=[Msi]::Open($path); $out=[ordered]@{}; $dir="$path.bin"; mkdir $dir | Out-Null
  foreach($t in [Msi]::Rows($db,'SELECT `Name` FROM `_Tables`','')){
    $q="SELECT * FROM ``$t``"
    $out[$t]=@{cols=([Msi]::Cols($db,$q,0) -join ',')+' :: '+([Msi]::Cols($db,$q,1) -join ',');rows=[Msi]::Rows($db,$q,$(if($t -eq 'Binary'){$dir}else{''}))}
  }
  $out['~Summary']=@{cols='';rows=[Msi]::Summary($db)}
  $out
}
$a=Dump $Old; $b=Dump $New
foreach($t in (@($a.Keys)+@($b.Keys) | sort -Unique)){
  if(!$a.Contains($t) -or !$b.Contains($t)){ "TABLE ONLY IN ONE: $t, old: $($a.Contains($t))"; continue }
  $c=@(Compare-Object @($a[$t].rows) @($b[$t].rows))
  "TABLE {0,-28} old {1,4} new {2,4} rows, differing {3}{4}" -f $t,$a[$t].rows.Count,$b[$t].rows.Count,$c.Count,$(if($a[$t].cols -ne $b[$t].cols){' COLUMNS DIFFER'})
  $c | select -First 12 | % { $l="   DIFF $($_.SideIndicator) $($_.InputObject)"; $l.Substring(0,[Math]::Min(300,$l.Length)) }
}
"--- Binary"; $b['Binary'].rows
"--- Property"; $b['Property'].rows | ?{$_ -match '^(UpgradeCode|ProductVersion|ProductName) '}
"--- payload"
$i=0; $h=foreach($m in $Old,$New){ $i++; $d="$env:RUNNER_TEMP\p$i"; $p=Start-Process msiexec -ArgumentList "/a `"$m`" /qn TARGETDIR=`"$d`"" -Wait -PassThru; if($p.ExitCode){throw "msiexec $($p.ExitCode)"}
 ,@(gci $d -Recurse -File | ? Extension -ne '.msi' | %{ "$([IO.Path]::GetRelativePath($d,$_.FullName)) $((Get-FileHash $_.FullName).Hash)" } | sort) }
"files old $($h[0].Count) new $($h[1].Count), differing $(@(Compare-Object $h[0] $h[1]).Count)"
"--- signatures of the custom action libraries"
gci "$Old.bin","$New.bin" -File | % { $x="$env:RUNNER_TEMP\sig.dll"; Copy-Item $_.FullName $x -Force; if([IO.File]::ReadAllBytes($x)[0] -eq 77){ $g=Get-AuthenticodeSignature $x; $v=(gi $x).VersionInfo; "$($_.FullName) | $($g.Status) | $($g.SignerCertificate.Subject) | $($v.FileVersion) | $($v.ProductVersion) | $($v.CompanyName)" } }
