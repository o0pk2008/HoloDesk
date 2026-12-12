package main

import (
	"encoding/json"
	"net/http/httptest"
	"os"
	"path/filepath"
	"testing"
)

func TestDesktop(t *testing.T) {
	root = t.TempDir()
	key = "testing"
	for _, name := range []string{"照片.JPG", "movie.mp4", "secret.txt", "link.lnk"} {
		if err := os.WriteFile(filepath.Join(root, name), []byte("0123456789"), 0600); err != nil {
			t.Fatal(err)
		}
	}
	get := func(path, token string) *httptest.ResponseRecorder {
		w := httptest.NewRecorder()
		r := httptest.NewRequest("GET", path, nil)
		r.Header.Set("Authorization", "Bearer "+token)
		r.Header.Set("Range", "bytes=2-5")
		handler().ServeHTTP(w, r)
		return w
	}
	if get("/api/desk", "").Code != 401 || get("/api/windows", key).Code != 403 {
		t.Fatal("access control")
	}
	if get("/media/secret.txt", key).Code != 404 || get("/media/"+sign("secret.txt"), key).Code != 404 {
		t.Fatal("non-media exposure")
	}
	var data struct{ Files []Entry }
	if err := json.Unmarshal(get("/api/desk", key).Body.Bytes(), &data); err != nil || len(data.Files) != 4 {
		t.Fatal(err, data)
	}
	for _, f := range data.Files {
		switch f.Kind {
		case "videos", "images":
			w := get(f.URL, "")
			if w.Code != 206 || w.Body.String() != "2345" {
				t.Fatal(f, w.Code)
			}
		case "docs", "apps":
			if f.URL != "" {
				t.Fatal(f)
			}
		default:
			t.Fatal(f)
		}
	}
}
