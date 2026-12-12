package main

import (
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"embed"
	"encoding/hex"
	"encoding/json"
	"flag"
	"fmt"
	"golang.org/x/sys/windows"
	"io/fs"
	"log"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"strings"
	"sync/atomic"
	"syscall"
	"time"
)

//go:embed dist
var static embed.FS
var root, key string
var control bool
var media atomic.Value

type Entry struct {
	Name, Kind, URL string
	Size, Time      int64
}

var formats = map[string]string{"images": "jpg jpeg png bmp webp gif avif", "videos": "mp4 webm mov m4v", "audio": "mp3 wav ogg m4a flac", "docs": "doc docx pdf txt md ppt pptx xls xlsx csv rtf json", "apps": "lnk url exe bat cmd msi"}

func classify(name string) string {
	ext := strings.TrimPrefix(strings.ToLower(filepath.Ext(name)), ".")
	for k, v := range formats {
		if ext != "" && strings.Contains(" "+v+" ", " "+ext+" ") {
			return k
		}
	}
	return "other"
}
func sign(s string) string {
	mac := hmac.New(sha256.New, []byte(key))
	mac.Write([]byte(s))
	return hex.EncodeToString(mac.Sum(nil)[:16])
}
func entries() ([]Entry, error) {
	list, err := os.ReadDir(root)
	if err != nil {
		return nil, err
	}
	out := []Entry{}
	index := map[string]string{}
	for _, d := range list {
		i, e := d.Info()
		if e != nil || i.Sys().(*syscall.Win32FileAttributeData).FileAttributes&(windows.FILE_ATTRIBUTE_HIDDEN|windows.FILE_ATTRIBUTE_SYSTEM|windows.FILE_ATTRIBUTE_REPARSE_POINT) != 0 {
			continue
		}
		k := classify(d.Name())
		u := ""
		if d.IsDir() {
			k = "other"
		} else if k == "images" || k == "videos" || k == "audio" {
			u = "/media/" + sign(d.Name())
			index[u] = d.Name()
		}
		out = append(out, Entry{d.Name(), k, u, i.Size(), i.ModTime().UnixMilli()})
	}
	media.Store(index)
	return out, nil
}
func handler() http.Handler {
	files, _ := fs.Sub(static, "dist")
	staticServer := http.FileServer(http.FS(files))
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		h := w.Header()
		h.Set("X-Content-Type-Options", "nosniff")
		h.Set("Referrer-Policy", "no-referrer")
		h.Set("Cache-Control", "no-store")
		h.Set("Cross-Origin-Resource-Policy", "same-origin")
		h.Set("Content-Security-Policy", "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; frame-ancestors 'none'; base-uri 'none'")
		p := r.URL.Path
		if strings.HasPrefix(p, "/media/") {
			index, _ := media.Load().(map[string]string)
			if name, ok := index[p]; ok {
				path := filepath.Join(root, name)
				ptr, err := windows.UTF16PtrFromString(path)
				if err == nil {
					handle, err := windows.CreateFile(ptr, windows.GENERIC_READ, windows.FILE_SHARE_READ|windows.FILE_SHARE_WRITE|windows.FILE_SHARE_DELETE, nil, windows.OPEN_EXISTING, windows.FILE_FLAG_OPEN_REPARSE_POINT, 0)
					if err == nil {
						file := os.NewFile(uintptr(handle), path)
						defer file.Close()
						st, err := file.Stat()
						if err == nil && st.Mode().IsRegular() && st.Sys().(*syscall.Win32FileAttributeData).FileAttributes&(windows.FILE_ATTRIBUTE_HIDDEN|windows.FILE_ATTRIBUTE_SYSTEM|windows.FILE_ATTRIBUTE_REPARSE_POINT) == 0 {
							http.ServeContent(w, r, name, st.ModTime(), file)
							return
						}
					}
				}
			}
			http.NotFound(w, r)
			return
		}
		if !strings.HasPrefix(p, "/api/") {
			staticServer.ServeHTTP(w, r)
			return
		}
		if key == "" || !hmac.Equal([]byte(r.Header.Get("Authorization")), []byte("Bearer "+key)) {
			http.Error(w, "pair", 401)
			return
		}
		h.Set("Content-Type", "application/json")
		enc := json.NewEncoder(w)
		switch p {
		case "/api/desk":
			data, e := entries()
			if e != nil {
				http.Error(w, "desktop unavailable", 500)
				return
			}
			enc.Encode(map[string]any{"files": data, "control": control})
		case "/api/windows":
			if !control {
				http.Error(w, "disabled", 403)
				return
			}
			list := windowsList()
			if r.Method == "GET" {
				enc.Encode(list)
				return
			}
			var req struct{ ID, Action string }
			if r.Method == "POST" && json.NewDecoder(http.MaxBytesReader(w, r.Body, 1024)).Decode(&req) == nil {
				for _, v := range list {
					if v.ID == req.ID && v.act(req.Action) {
						enc.Encode(true)
						return
					}
				}
			}
			http.Error(w, "action failed", 409)
		default:
			http.NotFound(w, r)
		}
	})
}
func main() {
	addr := flag.String("listen", "0.0.0.0:8787", "HTTP address")
	flag.StringVar(&root, "root", "", "shared folder (default Desktop)")
	flag.BoolVar(&control, "control", false, "allow paired clients to manage windows")
	flag.Parse()
	if root == "" {
		var err error
		root, err = windows.KnownFolderPath(windows.FOLDERID_Desktop, 0)
		if err != nil {
			log.Fatal(err)
		}
	}
	if _, e := entries(); e != nil {
		log.Fatal(e)
	}
	b := make([]byte, 12)
	if _, e := rand.Read(b); e != nil {
		log.Fatal(e)
	}
	key = hex.EncodeToString(b)
	ln, e := net.Listen("tcp4", *addr)
	if e != nil {
		log.Fatal(e)
	}
	fmt.Printf("HoloDesk %s | %s | control=%v\nPairing key: %s\n", ln.Addr(), root, control, key)
	if f := os.Getenv("HOLODESK_KEY_FILE"); f != "" {
		if e = os.WriteFile(f, []byte(key), 0600); e != nil {
			log.Fatal(e)
		}
	}
	log.Fatal((&http.Server{Handler: handler(), ReadHeaderTimeout: 5 * time.Second, IdleTimeout: 60 * time.Second}).Serve(ln))
}
