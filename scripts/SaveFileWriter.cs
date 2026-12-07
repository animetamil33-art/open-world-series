using System;
using System.IO;
using System.Text;
using Godot;
namespace OpenWorldSeries;
/// <summary>Flush a same-directory temporary file, then replace. Never truncate the prior save.</summary>
public static class SaveFileWriter
{
 public static bool Write(string userPath,string text,Action beforeReplace=null)
 {
  string destination=ProjectSettings.GlobalizePath(userPath);
  string temporary=destination+".pending-"+Guid.NewGuid().ToString("N");
  try
  {
   byte[] data=Encoding.UTF8.GetBytes(text);
   using(var stream=new FileStream(temporary,FileMode.CreateNew,System.IO.FileAccess.Write,FileShare.None))
   {stream.Write(data,0,data.Length);stream.Flush(true);}
   // Optional fault-injection seam, unused by production save callers.
   beforeReplace?.Invoke();
   File.Move(temporary,destination,true);
   return true;
  }
  catch(Exception e) when(e is IOException or UnauthorizedAccessException or NotSupportedException)
  {return false;}
  finally
  {
   try{if(File.Exists(temporary))File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
}
