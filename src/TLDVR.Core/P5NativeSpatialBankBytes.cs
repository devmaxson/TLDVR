using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TLDVR.Core;

// Pure native-definition wrapper builder. No filesystem/native API calls.
// The source bank stays loaded and unchanged; only selected original one-shot
// definitions receive unique VR node/event IDs in a separate small memory bank.
internal static partial class P5NativeSpatialBankBytes
{
    internal const string BankName="TLDVR_260_MechanicsSpatial";
    internal static uint Id(string name)
    {
        uint value=2166136261;
        foreach(var b in Encoding.UTF8.GetBytes(name.ToLowerInvariant()))value=unchecked(value*16777619)^b;
        return value;
    }
    internal static string EventName(string original)=>"TLDVR_260_"+original;
    internal static uint[] OriginalTargets()=>Events.Select(e=>e.Target).ToArray();
    internal static bool TryEvent(string original,out string alias)
    {
        foreach(var spec in Events)if(spec.Name==original){alias=EventName(original);return true;}
        alias=null;return false;
    }
    internal static uint NodeId(uint original)=>Id("TLDVR_260_Node_"+original);
    internal static uint ActionId(uint originalEvent)=>Id("TLDVR_260_Action_"+originalEvent);
    private readonly struct NodeSpec
    {
        internal readonly uint Id;
        internal readonly byte Type,Flags,Spatial;
        internal readonly int Position;
        internal readonly int[] References;
        internal readonly int ChildrenOffset;
        internal readonly uint[] Children;
        internal NodeSpec(uint id,byte type,int position,byte flags,byte spatial,int[] references,int childrenOffset,uint[] children)
        {Id=id;Type=type;Position=position;Flags=flags;Spatial=spatial;References=references;ChildrenOffset=childrenOffset;Children=children;}
    }
    private readonly struct EventSpec
    {
        internal readonly string Name;
        internal readonly uint Id,Action,Target;
        internal EventSpec(string name,uint id,uint action,uint target){Name=name;Id=id;Action=action;Target=target;}
    }
    private static uint U32(byte[] b,int offset)=>BitConverter.ToUInt32(b,offset);
    private static void Put(byte[] b,int offset,uint value)=>Buffer.BlockCopy(BitConverter.GetBytes(value),0,b,offset,4);
    private static Dictionary<uint,byte[]> Entries(byte[] bank,HashSet<uint> selected,out HashSet<uint> identities)
    {
        if(!BitConverter.IsLittleEndian||bank.Length<20||Encoding.ASCII.GetString(bank,0,4)!="BKHD"||U32(bank,8)!=150)throw new InvalidDataException("Exact native Wwise150 bank required");
        var result=new Dictionary<uint,byte[]>();identities=new HashSet<uint>();int offset=0;bool found=false;
        while(offset<bank.Length){
            int size=checked((int)U32(bank,offset+4)),end=checked(offset+8+size);
            if(end>bank.Length)throw new InvalidDataException("Invalid native bank chunk extent");
            if(Encoding.ASCII.GetString(bank,offset,4)=="HIRC"){
                if(found)throw new InvalidDataException("Multiple HIRC chunks");found=true;
                int count=checked((int)U32(bank,offset+8)),cursor=offset+12;
                if(count<1||count>100000)throw new InvalidDataException("Unexpected native hierarchy count");
                for(int i=0;i<count;i++){
                    int length=checked((int)U32(bank,cursor+1)+5);
                    if(length<9||cursor+length>end)throw new InvalidDataException("Invalid native hierarchy entry");
                    uint id=U32(bank,cursor+5);if(!identities.Add(id))throw new InvalidDataException("Duplicate native hierarchy ID");
                    if(selected.Contains(id)){var bytes=new byte[length];Buffer.BlockCopy(bank,cursor,bytes,0,length);result.Add(id,bytes);}cursor+=length;
                }
                if(cursor!=end)throw new InvalidDataException("Native hierarchy extent differs");
            }
            offset=end;
        }
        if(!found||offset!=bank.Length)throw new InvalidDataException("Incomplete native bank");
        return result;
    }
    private static void Hash(byte[] bytes,string expected)
    {if(Convert.ToHexString(SHA256.HashData(bytes))!=expected)throw new InvalidDataException("Native source bank changed; retain original sounds");}
    internal static byte[] Build(byte[] structures,byte[] events)
    {
        Hash(structures,StructuresSHA256);Hash(events,EventsSHA256);
        var original=Entries(structures,new HashSet<uint>(Nodes.Select(n=>n.Id)),out var originalIds);
        var wantedDispatch=new HashSet<uint>();foreach(var entry in Events){wantedDispatch.Add(entry.Id);wantedDispatch.Add(entry.Action);}
        var dispatch=Entries(events,wantedDispatch,out var dispatchIds);var output=new List<byte[]>();
        var owned=new HashSet<uint>(Nodes.Select(n=>n.Id));var generated=new HashSet<uint>();
        foreach(var spec in Nodes){
            var bytes=(byte[])original[spec.Id].Clone();
            if(bytes[0]!=spec.Type||U32(bytes,5)!=spec.Id)throw new InvalidDataException("Native sound-node identity differs");
            if(spec.ChildrenOffset>=0){
                uint count=U32(bytes,spec.ChildrenOffset);
                if(spec.ChildrenOffset+4+count*4!=bytes.Length)throw new InvalidDataException("Native actor child-list extent differs");
                var pruned=new byte[spec.ChildrenOffset+4+spec.Children.Length*4];
                Buffer.BlockCopy(bytes,0,pruned,0,spec.ChildrenOffset);Put(pruned,spec.ChildrenOffset,(uint)spec.Children.Length);
                for(int i=0;i<spec.Children.Length;i++){if(!owned.Contains(spec.Children[i]))throw new InvalidDataException("Foreign actor child");Put(pruned,spec.ChildrenOffset+4+i*4,NodeId(spec.Children[i]));}
                Put(pruned,1,(uint)pruned.Length-5);bytes=pruned;
            }
            Put(bytes,5,NodeId(spec.Id));
            if(!generated.Add(NodeId(spec.Id)))throw new InvalidDataException("VR sound-node collision");
            foreach(int reference in spec.References){uint id=U32(bytes,reference);if(!owned.Contains(id))throw new InvalidDataException("Unknown native internal node reference");Put(bytes,reference,NodeId(id));}
            if(spec.Position>=0){
                if(bytes[spec.Position]!=0)throw new InvalidDataException("Original explicit positioning differs");
                var expanded=new byte[bytes.Length+1];Buffer.BlockCopy(bytes,0,expanded,0,spec.Position);
                expanded[spec.Position]=spec.Flags;expanded[spec.Position+1]=spec.Spatial;
                Buffer.BlockCopy(bytes,spec.Position+1,expanded,spec.Position+2,bytes.Length-spec.Position-1);
                Put(expanded,1,U32(bytes,1)+1);bytes=expanded;
            }
            output.Add(bytes);
        }
        uint bankId=Id(BankName);
        foreach(var spec in Events){
            if(Id(spec.Name)!=spec.Id)throw new InvalidDataException("Native event/hash identity differs");
            var sourceEvent=dispatch[spec.Id];var action=(byte[])dispatch[spec.Action].Clone();
            if(sourceEvent[0]!=4||sourceEvent.Length!=14||sourceEvent[9]!=1||U32(sourceEvent,10)!=spec.Action
                ||action[0]!=3||BitConverter.ToUInt16(action,9)!=1027||U32(action,11)!=spec.Target
                ||U32(action,action.Length-8)!=886466421||U32(action,action.Length-4)!=0)throw new InvalidDataException("Native one-shot action contract differs");
            uint eventId=Id(EventName(spec.Name)),actionId=ActionId(spec.Id);
            if(!generated.Add(eventId)||!generated.Add(actionId))throw new InvalidDataException("VR event/action collision");
            Put(action,5,actionId);Put(action,11,NodeId(spec.Target));Put(action,action.Length-8,bankId);output.Add(action);
            var e=(byte[])sourceEvent.Clone();Put(e,5,eventId);Put(e,10,actionId);output.Add(e);
        }
        if(generated.Contains(bankId)||generated.Any(id=>originalIds.Contains(id)||dispatchIds.Contains(id)))throw new InvalidDataException("VR hierarchy ID collides with original native hierarchy");
        int headerLength=checked((int)U32(structures,4)+8);var header=new byte[headerLength];Buffer.BlockCopy(structures,0,header,0,headerLength);Put(header,12,bankId);
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
        writer.Write(header);writer.Write(Encoding.ASCII.GetBytes("HIRC"));writer.Write(checked((uint)(4+output.Sum(b=>b.Length))));writer.Write((uint)output.Count);
        foreach(var entry in output)writer.Write(entry);
        return stream.ToArray();
    }
}
