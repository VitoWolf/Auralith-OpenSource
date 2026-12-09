using System.Reflection;
using System.Text.Json;
var assembly=Assembly.Load("Auralith");
var wolf=assembly.GetType("Wolf",true)!;
object Parse(string method,string json,string kind){
 using var doc=JsonDocument.Parse(json);
 return wolf.GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,method=="AudiusItem"?new object[]{doc.RootElement,kind}:new object[]{doc.RootElement,kind,"","",""})!;
}
object? P(object obj,string name)=>obj.GetType().GetProperty(name)!.GetValue(obj);
void Check(bool valid,string name){if(!valid)throw new Exception("Catalog contract: "+name);}
var publicTrack=Parse("AudiusItem","""{"id":"D7KyD","title":"Example","duration":180,"is_streamable":true,"user":{"id":"ABCD","name":"Artist"},"artwork":{"480x480":"https://creatornode2.audius.co/content/example.jpg"}}""","track");
Check((string?)P(publicTrack,"key")=="audius:track:D7KyD","track identity");Check((bool?)P(publicTrack,"available")==true,"public track");Check((string?)P(publicTrack,"artist")=="Artist","artist");Check((double?)P(publicTrack,"duration")==180,"duration");Check(((string?)P(publicTrack,"image"))!.StartsWith("https://"),"artwork");
var gated=Parse("AudiusItem","""{"id":"locked","title":"Paid","is_stream_gated":true,"user":{"id":"ABCD","name":"Artist"}}""","track");Check((bool?)P(gated,"available")==false,"gated blocked");
var denied=Parse("AudiusItem","""{"id":"hidden","title":"Hidden","access":{"stream":false}}""","track");Check((bool?)P(denied,"available")==false,"access blocked");
var album=Parse("AudiusItem","""{"id":"a1","playlist_name":"Album","is_album":true,"user":{"id":"ABCD","name":"Artist"}}""","playlist");Check((string?)P(album,"kind")=="album","album");
var j=Parse("JamendoItem","""{"id":"42","name":"Track","artist_name":"Artist","artist_id":"7","album_name":"Album","duration":"222","image":"https://usercontent.jamendo.com/image"}""","track");Check((string?)P(j,"key")=="jamendo:track:42","Jamendo ID");Check((double?)P(j,"duration")==222,"Jamendo duration");
Console.WriteLine("PASS catalog provider JSON contracts: public/gated/access, albums and metadata");
