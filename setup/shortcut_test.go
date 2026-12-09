package main

import (
 "os"
 "path/filepath"
 "testing"
)
func TestFullLinkIdentity(t *testing.T) {
 dir:=t.TempDir()
 target:=filepath.Join(dir,"AuralithFull.exe")
 icon:=filepath.Join(dir,"Auralith-0.1.6.ico")
 lite:=filepath.Join(dir,"AuralithLite.exe")
 self,e:=os.Executable();if e!=nil{t.Fatal(e)}
 for _,p:=range []string{target,lite}{if e:=copyFile(self,p);e!=nil{t.Fatal(e)}}
 if e:=copyFile(filepath.Join("..","Auralith","ui","auralith.ico"),icon);e!=nil{t.Fatal(e)}
 if e:=shortcut(filepath.Join(dir,"Auralith Full.lnk"),target,target);e!=nil{t.Fatal(e)}
 if e:=shortcut(filepath.Join(dir,"Auralith Lite.lnk"),lite,lite);e!=nil{t.Fatal(e)}
 prior,_,e:=shortcutDetails(filepath.Join(dir,"Auralith Full.lnk"))
 if e!=nil||!sameLinkPath(prior,target){t.Fatalf("old shortcut target=%q expected=%q error=%v",prior,target,e)}
 if e:=installFullLink(dir,target,icon);e!=nil{t.Fatal(e)}
 if exists(filepath.Join(dir,"Auralith Full.lnk")){t.Fatal("old Full link not removed")}
 got,gotIcon,e:=shortcutDetails(filepath.Join(dir,"Auralith.lnk"))
 if e!=nil||!sameLinkPath(got,target)||!sameLinkPath(gotIcon,icon){t.Fatalf("new link target=%q icon=%q error=%v",got,gotIcon,e)}
 got,_,e=shortcutDetails(filepath.Join(dir,"Auralith Lite.lnk"))
 if e!=nil||!sameLinkPath(got,lite){t.Fatalf("Lite link changed: %q %v",got,e)}
 if e:=shortcut(filepath.Join(dir,"Auralith Full.lnk"),lite,lite);e!=nil{t.Fatal(e)}
 if e:=installFullLink(dir,target,icon);e!=nil{t.Fatal(e)}
 got,_,e=shortcutDetails(filepath.Join(dir,"Auralith Full.lnk"))
 if e!=nil||!sameLinkPath(got,lite){t.Fatalf("unrelated old link was changed: %q %v",got,e)}
}
