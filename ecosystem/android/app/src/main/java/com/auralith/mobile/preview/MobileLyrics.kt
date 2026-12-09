package com.auralith.mobile.preview

internal object MobileLyrics {
 data class Line(val timeMs:Long,val text:String)
 private val timestamp=Regex("""\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]""")
 private val offsetTag=Regex("""(?im)^\[offset:\s*([+-]?\d{1,7})\]\s*$""")
 fun parse(raw:String):List<Line>{
  require(raw.toByteArray(Charsets.UTF_8).size<=262144){"File LRC troppo grande"}
  val offset=offsetTag.find(raw)?.groupValues?.get(1)?.toLongOrNull()?.coerceIn(-3600000,3600000)?:0
  val out=mutableListOf<Line>()
  for(line in raw.removePrefix("\uFEFF").lineSequence()){
   val matches=timestamp.findAll(line).toList()
   if(matches.isEmpty())continue
   val words=line.substring(matches.last().range.last+1).trim().take(500)
   if(words.isEmpty())continue
   for(m in matches){
    val fraction=m.groupValues[3].padEnd(3,'0').take(3).toLongOrNull()?:0
    val millis=(m.groupValues[1].toLong()*60+m.groupValues[2].toLong())*1000+fraction+offset
    out.add(Line(millis.coerceAtLeast(0),words))
    require(out.size<=5000){"Troppe righe LRC"}
   }
  }
  require(out.isNotEmpty()){"Nessun testo sincronizzato nel file LRC"}
  return out.distinct().sortedBy{it.timeMs}
 }
 fun active(lines:List<Line>,positionMs:Long):Int{
  var lo=0;var hi=lines.size
  while(lo<hi){val mid=(lo+hi)/2;if(lines[mid].timeMs<=positionMs)lo=mid+1 else hi=mid}
  return lo-1
 }
}
