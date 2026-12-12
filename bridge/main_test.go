package main

import (
	"net/http/httptest"
	"strings"
	"testing"
)

func TestBridge(t *testing.T) {
	var stream strings.Builder
	h := handler("local", &stream)
	for _, c := range []struct {
		key, data string
		code      int
	}{
		{"", `{"kind":"icons"}`, 401}, {"local", `{"kind":"close"}`, 400},
		{"local", `{"kind":"tap","x":3}`, 400}, {"local", `{"kind":"pair"}`, 204},
		{"local", `{"kind":"icons"}`, 204},
	} {
		w := httptest.NewRecorder()
		r := httptest.NewRequest("POST", "/gesture", strings.NewReader(c.data))
		r.Header.Set("Authorization", "Bearer "+c.key)
		h.ServeHTTP(w, r)
		if w.Code != c.code {
			t.Fatal(w.Code)
		}
	}
	if stream.String() != `{"Kind":"icons","X":0,"Y":0}`+"\n" {
		t.Fatal(stream.String())
	}
}
