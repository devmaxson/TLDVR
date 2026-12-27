using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace TLDVR.Core
{
    // One random local mapping shared only with the existing session archiver.
    // No disk backing file, polling, game memory access or per-frame work.
    // Keep this source compatible with the .NET Framework observer.
    internal sealed class SupportBuffer : IDisposable
    {
        private const int Slots=1728, Stride=544;
        private const string Latest="TLDVR-Latest.log";
        private static readonly Encoding Utf8=new UTF8Encoding(false);
        private readonly MemoryMappedFile map;
        private readonly MemoryMappedViewAccessor view;
        private readonly byte[] scratch=new byte[512];
        private long sequence;
        private readonly string key;

        public SupportBuffer(string token)
        {
            Guid parsed;
            if(!Guid.TryParseExact(token,"N",out parsed))throw new ArgumentException();
#if NET6_0_OR_GREATER
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
#endif
            key=token;
            map=MemoryMappedFile.CreateOrOpen(@"Local\TLDVR-Log-"+key,(Slots+1)*Stride);
            try{view=map.CreateViewAccessor();}
            catch{map.Dispose();throw;}
        }

        public void SetHeader(string header)
        {
            var n=Utf8.GetBytes(header,0,header.Length,scratch,0);
            view.WriteArray(32,scratch,0,n);
            view.Write(16,n);
        }

        public void Add(long at,int frame,string message)
        {
            if(message.Length>512 || Utf8.GetByteCount(message)>512)return;
            int n=Utf8.GetBytes(message,0,message.Length,scratch,0);
            long id=++sequence;
            long p=(1+(id-1)%Slots)*Stride;
            // Publish only a complete row. A crash midway through a slot
            // leaves earlier rows readable without any reader-side polling.
            view.Write(p,0L);
            view.Write(p+8,at);
            view.Write(p+16,frame);
            view.Write(p+20,n);
            view.WriteArray(p+32,scratch,0,n);
            System.Threading.Thread.MemoryBarrier();
            view.Write(p,id);
            view.Write(0,id);
            view.Write(8,at);
        }

        private string Text(long p,int n)
        {
            if(n<1 || n>scratch.Length)throw new InvalidDataException();
            view.ReadArray(p,scratch,0,n);
            return Utf8.GetString(scratch,0,n);
        }

        public static void Claim(string folder,string token)
        {
            Directory.CreateDirectory(folder);
            using(var owner=new FileStream(Path.Combine(folder,".support-owner"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                var path=Path.Combine(folder,Latest);
                if(File.Exists(path))
                {
                    var previous=Path.Combine(folder,"TLDVR-Previous.log");
                    if(File.Exists(previous))File.Replace(path,previous,null);
                    else File.Move(path,previous);
                }
                var bytes=Encoding.ASCII.GetBytes(token);
                owner.SetLength(0);
                owner.Write(bytes,0,bytes.Length);
            }
        }

        public static void Save(string folder,string token,string data,bool recovery)
        {
            var path=Path.Combine(folder,Latest);
            using(var owner=new FileStream(Path.Combine(folder,".support-owner"),FileMode.Open,FileAccess.Read,FileShare.None))
            {
                var bytes=new byte[32];
                if(owner.Read(bytes,0,32)!=32 || Encoding.ASCII.GetString(bytes)!=token)return;
                if(recovery && File.Exists(path))
                {
                    // A normal final report takes precedence. Keep any earlier
                    // incident report intact when appending the recovered tail.
                    using(var reader=new StreamReader(path,Utf8))
                    {
                        for(int i=0;i<4;i++)
                        {
                            var line=reader.ReadLine();
                            if(line==null)break;
                            if(line.StartsWith("State=closed",StringComparison.Ordinal))return;
                        }
                    }
                    File.AppendAllText(path,"\n"+data,Utf8);
                    return;
                }
                string tmp=Path.Combine(folder,".report-"+Guid.NewGuid().ToString("N")+".tmp");
                try{
                    File.WriteAllText(tmp,data,Utf8);
                    if(File.Exists(path))File.Replace(tmp,path,null);
                    else File.Move(tmp,path);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }

        // Called only after Windows signals the end of the exact game process.
        public void Recover(string folder,int exitCode)
        {
            long end=view.ReadInt64(0),last=view.ReadInt64(8);
            if(end<=0 || end>int.MaxValue || view.ReadInt32(16)<=0)return;
            var text=new StringBuilder(Text(32,view.ReadInt32(16)));
            text.Append("State=process-ended exitCode=").Append(exitCode).AppendLine(" recovered=True");
            text.AppendLine("\n[Recent events]");
            for(long id=Math.Max(1L,end-Slots+1);id<=end;id++)
            {
                long p=(1+(id-1)%Slots)*Stride;
                if(view.ReadInt64(p)!=id)continue;
                long at=view.ReadInt64(p+8);
                if(at<last-60000)continue;
                text.Append(at).Append(" | ").Append(view.ReadInt32(p+16)).Append(" | ")
                    .AppendLine(Text(p+32,view.ReadInt32(p+20)));
            }
            Save(folder,key,text.ToString(),true);
        }

        public void Dispose(){view.Dispose();map.Dispose();}
    }
}
