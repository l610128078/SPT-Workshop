using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Harbor
{
    // 7-Zip SDK: IStream.h and Archive/IArchive.h. Flatten inherited IUnknown slots.
    [ComVisible(true),Guid("23170F69-40C1-278A-0000-000300030000"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IArchiveInput {
        [PreserveSig] int Read(IntPtr buffer,uint size,IntPtr processed);
        [PreserveSig] int Seek(long offset,uint origin,IntPtr position);
    }
    [ComVisible(true),Guid("23170F69-40C1-278A-0000-000300020000"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IArchiveOutput {
        [PreserveSig] int Write(IntPtr buffer,uint size,IntPtr processed);
    }
    [ComVisible(true),Guid("23170F69-40C1-278A-0000-000600200000"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IExtractCallback {
        [PreserveSig] int SetTotal(ulong total);
        [PreserveSig] int SetCompleted(IntPtr completed);
        [PreserveSig] int GetStream(uint index,out IArchiveOutput stream,int mode);
        [PreserveSig] int PrepareOperation(int mode);
        [PreserveSig] int SetOperationResult(int result);
    }
    [ComImport,Guid("23170F69-40C1-278A-0000-000600600000"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IArchiveReader {
        [PreserveSig] int Open(IArchiveInput input,ref ulong searchLimit,IntPtr callback);
        [PreserveSig] int Close();
        [PreserveSig] int GetNumberOfItems(out uint count);
        [PreserveSig] int GetProperty(uint index,uint property,[MarshalAs(UnmanagedType.Struct)] out object value);
        [PreserveSig] int Extract(IntPtr indices,uint count,int test,IExtractCallback callback);
        [PreserveSig] int GetArchiveProperty(uint property,[MarshalAs(UnmanagedType.Struct)] out object value);
    }

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class ArchiveSource : IArchiveInput {
        readonly FileStream file;
        readonly byte[] buffer=new byte[131072];
        internal ArchiveSource(FileStream source){file=source;}
        public int Read(IntPtr dest,uint size,IntPtr processed){
            int n=file.Read(buffer,0,(int)Math.Min(size,(uint)buffer.Length));
            if(n!=0)Marshal.Copy(buffer,0,dest,n);
            if(processed!=IntPtr.Zero)Marshal.WriteInt32(processed,n);
            return 0;
        }
        public int Seek(long offset,uint origin,IntPtr position){
            long pos=file.Seek(offset,(SeekOrigin)origin);
            if(position!=IntPtr.Zero)Marshal.WriteInt64(position,pos);
            return 0;
        }
    }

    // All destinations come from Engine.Install. No archive path is passed to the decoder for writing.
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class ArchiveSink : IExtractCallback,IArchiveOutput,IDisposable {
        readonly Dictionary<uint,InputFile> pending;
        readonly string stage;
        readonly byte[] buffer=new byte[131072];
        FileStream output;
        long remaining;
        internal string Error;
        internal ArchiveSink(Dictionary<uint,InputFile> entries,string root){
            pending=entries.Where(x=>x.Value.Dest!=null).ToDictionary(x=>x.Key,x=>x.Value);
            stage=root;
        }
        public int SetTotal(ulong total){return 0;}
        public int SetCompleted(IntPtr completed){return 0;}
        public int PrepareOperation(int mode){return 0;}
        int Stop(string message){Error=message;return unchecked((int)0x80004004);}
        public int GetStream(uint index,out IArchiveOutput stream,int mode){
            stream=null;
            if(output!=null)return Stop("压缩包文件未完整结束。");
            InputFile f;
            if(mode!=0 || !pending.TryGetValue(index,out f))return 0;
            try{
                string path=Fs.Safe(stage,@"payload\"+f.Dest);
                Fs.Guard(path);Directory.CreateDirectory(Path.GetDirectoryName(path));
                output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                pending.Remove(index);remaining=f.Size;stream=this;return 0;
            }catch(Exception ex){return Stop(ex.Message);}
        }
        public int Write(IntPtr source,uint size,IntPtr processed){
            if(output==null || size>remaining)return Stop("解压数据超出声明长度。");
            try{
                for(int pos=0;pos<size;){
                    int n=(int)Math.Min(size-pos,buffer.Length);
                    Marshal.Copy(IntPtr.Add(source,pos),buffer,0,n);
                    output.Write(buffer,0,n);remaining-=n;pos+=n;
                }
                if(processed!=IntPtr.Zero)Marshal.WriteInt32(processed,(int)size);
                return 0;
            }catch(Exception ex){return Stop(ex.Message);}
        }
        public int SetOperationResult(int result){
            if(result!=0)return Stop("压缩包校验失败，文件可能损坏、加密或不完整。");
            if(output!=null && remaining!=0)return Stop("文件解压不完整。");
            Dispose();return 0;
        }
        internal bool Complete {get{return output==null && pending.Count==0 && Error==null;}}
        public void Dispose(){if(output!=null){output.Dispose();output=null;}}
    }

    public partial class Engine {
        [DllImport("7z.dll",ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
        static extern int CreateObject(ref Guid format,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IArchiveReader reader);

        // Numeric property IDs from the 7-Zip SDK (PropID.h).
        enum Prop : uint {Path=3,Directory=6,Size=7,Attributes=9,Encrypted=15,SplitBefore=16,SplitAfter=17,
            Anti=21,Volume=35,Posix=53,SymbolicLink=54,AlternateStream=63,Errors=71,HardLink=90,CopyLink=95}
        static object Property(IArchiveReader reader,uint index,Prop prop){
            object value;
            int hr=index==uint.MaxValue?reader.GetArchiveProperty((uint)prop,out value):reader.GetProperty(index,(uint)prop,out value);
            Fs.Check(hr==0,"无法读取压缩包属性。");
            return value;
        }
        Pack ImportArchive(string path,string title,string side,bool rar,Row[] adoption){
            string dll=Fs.Safe(AppDomain.CurrentDomain.BaseDirectory,"7z.dll");
            Fs.Guard(dll);
            Fs.Check(File.Exists(dll),"缺少 7z.dll，请完整解压工坊运行包。");
            using(var file=File.OpenRead(path)){
                var magic=new byte[8];
                Fs.Check(file.Read(magic,0,8)==8,"压缩包不完整。");
                string sig=BitConverter.ToString(magic);
                string id=rar?(sig.StartsWith("52-61-72-21-1A-07-00-")?"03":sig=="52-61-72-21-1A-07-01-00"?"CC":null)
                             :(sig.StartsWith("37-7A-BC-AF-27-1C-")?"07":null);
                Fs.Check(id!=null,"压缩包格式与扩展名不符，请检查下载文件。");
                file.Position=0;
                var format=new Guid("23170F69-40C1-278A-1000-000110"+id+"0000");
                var iid=typeof(IArchiveReader).GUID;
                IArchiveReader reader;
                Fs.Check(CreateObject(ref format,ref iid,out reader)==0 && reader!=null,"无法初始化 7-Zip 解压组件。");
                try{
                    ulong start=0;
                    Fs.Check(reader.Open(new ArchiveSource(file),ref start,IntPtr.Zero)==0,"无法读取压缩包，请检查文件是否损坏、加密或分卷。");
                    Fs.Check(!Convert.ToBoolean(Property(reader,uint.MaxValue,Prop.Volume)),"分卷压缩包请先完整解压，再导入文件夹。");
                    Fs.Check(Convert.ToUInt32(Property(reader,uint.MaxValue,Prop.Errors))==0,"压缩包头损坏或不完整。");
                    uint count;
                    Fs.Check(reader.GetNumberOfItems(out count)==0 && count<=20000,"压缩包条目过多或目录损坏。");
                    var files=new List<InputFile>();
                    var entries=new Dictionary<uint,InputFile>();
                    long total=0;
                    for(uint i=0;i<count;i++){
                        Func<Prop,object> get=p=>Property(reader,i,p);
                        string name=get(Prop.Path) as string;
                        Fs.Check(!String.IsNullOrEmpty(name),"压缩包路径为空。");
                        Fs.Check(!Convert.ToBoolean(get(Prop.Encrypted)),"加密压缩包请先自行解压，再导入文件夹。");
                        Fs.Check(!Convert.ToBoolean(get(Prop.SplitBefore)) && !Convert.ToBoolean(get(Prop.SplitAfter)),"不支持分卷压缩包。");
                        uint attr=Convert.ToUInt32(get(Prop.Attributes));
                        Fs.Check((attr & 0x400)==0 && ((attr>>16)&0xf000)!=0xa000 && (Convert.ToUInt32(get(Prop.Posix))&0xf000)!=0xa000
                            && get(Prop.SymbolicLink)==null && get(Prop.HardLink)==null && get(Prop.CopyLink)==null
                            && !Convert.ToBoolean(get(Prop.AlternateStream)) && !Convert.ToBoolean(get(Prop.Anti)),"不支持包内链接、附加数据流或删除标记。");
                        if(Convert.ToBoolean(get(Prop.Directory))){
                            foreach(string bit in name.Replace('/','\\').Split('\\'))Fs.Name(bit);
                            continue;
                        }
                        object length=get(Prop.Size);
                        Fs.Check(length!=null && Convert.ToUInt64(length)<=2147483648UL,"文件大小未知或超过 2 GB。");
                        long bytes=Convert.ToInt64(length);total+=bytes;
                        Fs.Check(total<=4294967296L,"模组总大小超过 4 GB，已停止。");
                        int before=files.Count;
                        AddInput(files,name,bytes,null);
                        if(files.Count!=before)entries.Add(i,files[before]);
                    }
                    return Install(title,files,side,stage=>{
                        using(var sink=new ArchiveSink(entries,stage)){
                            int hr=reader.Extract(IntPtr.Zero,uint.MaxValue,0,sink);
                            Fs.Check(hr==0 && sink.Complete,sink.Error??"压缩包解压失败或内容不完整，未导入。");
                        }
                    },adoption);
                }finally{reader.Close();Marshal.FinalReleaseComObject(reader);}
            }
        }
    }
}
