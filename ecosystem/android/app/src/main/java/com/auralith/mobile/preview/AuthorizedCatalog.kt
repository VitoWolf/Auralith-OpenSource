package com.auralith.mobile.preview
import org.json.JSONObject
import java.net.URI
import java.util.Locale
data class AuthorizedTrack(val id:String,val title:String,val artist:String,val album:String,val url:String)
object AuthorizedCatalog{
 private fun text(o:JSONObject,k:String,max:Int,required:Boolean=true):String{val raw=o.opt(k);require(raw is String||(!required&&raw==null)){"Campo "+k+" non valido"};val v=(raw as? String? ?: "").trim();require(v.length<=max&&v.none{it.isISOControl()}&&(!required||v.isNotEmpty())){"Campo "+k+" non valido"};return v}
 fun parse(raw:String):List<AuthorizedTrack>{require(raw.toByteArray(Charsets.UTF_8).size<=1048576){"Catalogo troppo grande"};val root=JSONObject(raw);require(root.optString("format")=="auralith-authorized-catalog-v1"){"Formato catalogo non riconosciuto"};val items=root.getJSONArray("tracks");require(items.length() in 1..500){"Inserisci da 1 a 500 brani"};val ids=mutableSetOf<String>();return (0 until items.length()).map{i->val o=items.getJSONObject(i);val id=text(o,"id",80);require(Regex("[A-Za-z0-9._-]{1,80}").matches(id)&&ids.add(id)){"ID non valido o duplicato"};val url=text(o,"url",4096);val u=URI(url);require(u.scheme.equals("https",true)&&!u.host.isNullOrBlank()&&u.rawUserInfo==null&&u.rawFragment==null){"URL HTTPS non valido"};AuthorizedTrack(id,text(o,"title",200),text(o,"artist",200),text(o,"album",200,false),u.toASCIIString())}}
 fun search(items:List<AuthorizedTrack>,query:String):List<AuthorizedTrack>{val terms=query.trim().lowercase(Locale.ROOT).split(Regex("\\s+")).filter{it.isNotBlank()};return items.filter{t->val text=(t.title+" "+t.artist+" "+t.album).lowercase(Locale.ROOT);terms.all{text.contains(it)}}}
}
