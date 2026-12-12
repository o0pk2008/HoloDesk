package main

import (
	"crypto/hmac"
	"crypto/rand"
	"embed"
	"encoding/hex"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"io/fs"
	"net"
	"net/http"
	"os"
	"sync"
	"time"
)

//go:embed dist
var bundle embed.FS

type gesture struct {
	Kind string
	X, Y float64
}

func handler(secret string, output io.Writer) http.Handler {
	dir, _ := fs.Sub(bundle, "dist")
	pages := http.FileServer(http.FS(dir))
	var mu sync.Mutex
	enc := json.NewEncoder(output)
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Security-Policy", "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'")
		w.Header().Set("Referrer-Policy", "no-referrer")
		w.Header().Set("Cross-Origin-Resource-Policy", "same-origin")
		if r.URL.Path != "/gesture" {
			pages.ServeHTTP(w, r)
			return
		}
		if r.Method != "POST" || secret == "" || !hmac.Equal([]byte("Bearer "+secret), []byte(r.Header.Get("Authorization"))) {
			w.WriteHeader(401)
			return
		}
		var g gesture
		if json.NewDecoder(http.MaxBytesReader(w, r.Body, 512)).Decode(&g) != nil {
			w.WriteHeader(400)
			return
		}
		switch g.Kind {
		case "pair":
			w.WriteHeader(204)
			return
		case "point", "tap":
			if g.X < 0 || g.X > 1 || g.Y < 0 || g.Y > 1 {
				w.WriteHeader(400)
				return
			}
		case "rotate", "scale":
			if g.X < -1 || g.X > 2 {
				w.WriteHeader(400)
				return
			}
		case "lost", "icons", "windows", "back":
		default:
			w.WriteHeader(400)
			return
		}
		mu.Lock()
		defer mu.Unlock()
		if enc.Encode(g) != nil {
			w.WriteHeader(503)
			return
		}
		w.WriteHeader(204)
	})
}
func main() {
	addr := flag.String("listen", "0.0.0.0:8787", "gesture listener")
	flag.Parse()
	listener, err := net.Listen("tcp4", *addr)
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
	b := make([]byte, 12)
	if _, err = rand.Read(b); err != nil {
		panic(err)
	}
	token := hex.EncodeToString(b)
	fmt.Fprintln(os.Stderr, listener.Addr().String())
	fmt.Println(token)
	go func() { io.Copy(io.Discard, os.Stdin); os.Exit(0) }()
	server := http.Server{Handler: handler(token, os.Stdout), ReadHeaderTimeout: 4 * time.Second, ReadTimeout: 5 * time.Second, IdleTimeout: 30 * time.Second}
	server.Serve(listener)
}
