using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Launcher {
    static string Quote(string value){
        var result=new StringBuilder("\"");int slashes=0;
        foreach(char c in value){if(c=='\\'){slashes++;continue;}result.Append('\\',c=='"'?slashes*2+1:slashes);result.Append(c);slashes=0;}
        result.Append('\\',slashes*2);return result.Append('"').ToString();
    }
    [STAThread] static int Main(string[] args){
        try{
            string hash;byte[] payload;
            using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("AgendaBar.Payload"))using(var buffer=new MemoryStream()){
                resource.CopyTo(buffer);payload=buffer.ToArray();
            }
            using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(payload)).Replace("-","").ToLowerInvariant();
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgendaBar","runtime",hash);
            using(var mutex=new Mutex(false,"Local\\AgendaBar-Unpack-"+hash)){
                bool owned;try{owned=mutex.WaitOne(TimeSpan.FromSeconds(45));}catch(AbandonedMutexException){owned=true;}
                if(!owned)throw new IOException("另一个 AgendaBar 正在准备程序文件，请稍后重试。");
                try{
                    string marker=Path.Combine(root,".ready");
                    if(!File.Exists(marker)){
                        Directory.CreateDirectory(root);
                        string prefix=Path.GetFullPath(root)+Path.DirectorySeparatorChar;
                        using(var stream=new MemoryStream(payload))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))foreach(var entry in zip.Entries){
                            string destination=Path.GetFullPath(Path.Combine(root,entry.FullName));
                            if(!destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("程序包路径无效。");
                            if(string.IsNullOrEmpty(entry.Name)){Directory.CreateDirectory(destination);continue;}
                            Directory.CreateDirectory(Path.GetDirectoryName(destination));entry.ExtractToFile(destination,true);
                        }
                        File.WriteAllText(marker,hash);
                    }
                }finally{mutex.ReleaseMutex();}
            }
            bool command=args.Length>0;
            var start=new ProcessStartInfo(Path.Combine(root,"AgendaBar.exe"),string.Join(" ",args.Select(Quote))){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.CurrentDirectory,RedirectStandardOutput=command,RedirectStandardError=command};
            if(command){start.StandardOutputEncoding=Encoding.UTF8;start.StandardErrorEncoding=Encoding.UTF8;}
            using(var process=Process.Start(start)){
                if(command){
                    using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true})
                    using(var error=new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true}){
                        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();process.WaitForExit();
                        output.Write(stdout.GetAwaiter().GetResult());error.Write(stderr.GetAwaiter().GetResult());
                    }
                }else process.WaitForExit();
                return process.ExitCode;
            }
        }catch(Exception error){
            if(args.Length==0)MessageBox.Show(error.Message,"AgendaBar",MessageBoxButtons.OK,MessageBoxIcon.Error);
            else using(var writer=new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)))writer.WriteLine(error.Message);
            return 1;
        }
    }
}
