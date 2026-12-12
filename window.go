package main

import (
	"fmt"
	"golang.org/x/sys/windows"
	"sync"
	"syscall"
	"unsafe"
)

var user = windows.NewLazySystemDLL("user32.dll")

type Window struct {
	ID, Title string
	hwnd      uintptr
}

func call(fn string, args ...uintptr) uintptr { v, _, _ := user.NewProc(fn).Call(args...); return v }

var enumeration sync.Mutex
var found []Window
var callback = syscall.NewCallback(func(hwnd, ctx uintptr) uintptr {
	if call("IsWindowVisible", hwnd) == 0 || call("GetWindow", hwnd, 4) != 0 || hwnd == call("GetShellWindow") {
		return 1
	}
	var buf [512]uint16
	call("GetWindowTextW", hwnd, uintptr(unsafe.Pointer(&buf[0])), 512)
	name := windows.UTF16ToString(buf[:])
	if name != "" && name != "Program Manager" {

		found = append(found, Window{sign(fmt.Sprint(hwnd, "/", name)), name, hwnd})
	}
	return 1
})

func windowsList() []Window {
	enumeration.Lock()
	defer enumeration.Unlock()
	found = []Window{}
	call("EnumWindows", callback, 0)
	return found
}
func (w Window) act(a string) bool {
	switch a {
	case "focus":
		if call("IsIconic", w.hwnd) != 0 {
			call("ShowWindowAsync", w.hwnd, 9)
		}
		return call("SetForegroundWindow", w.hwnd) != 0
	case "minimize":
		return call("ShowWindowAsync", w.hwnd, 6) != 0
	case "close":
		return call("PostMessageW", w.hwnd, 0x10, 0, 0) != 0
	}
	return false
}
