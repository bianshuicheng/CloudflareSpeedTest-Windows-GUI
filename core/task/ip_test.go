package task

import (
	"net"
	"net/http"
	"testing"
)

func TestSampleStaysInsideCIDR(t *testing.T) {
	for _, text := range []string{"192.0.2.129/25", "2001:db8::4/126", "2001:db8::/32", "::/0"} {
		group, err := parseRange(text)
		if err != nil {
			t.Fatal(err)
		}
		_, network, err := net.ParseCIDR(text)
		if err != nil {
			t.Fatal(err)
		}
		for i := 0; i < group.count; i++ {
			if address := group.address(i); !network.Contains(address.IP) {
				t.Fatalf("%s produced address %s outside its range", text, address)
			}
		}
	}
}

func TestAllIPv4StartsAtNetworkBoundary(t *testing.T) {
	old := TestAll
	defer func() { TestAll = old }()
	TestAll = true
	group, err := parseRange("192.0.2.5/30")
	if err != nil {
		t.Fatal(err)
	}
	if group.count != 4 || group.address(0).String() != "192.0.2.4" || group.address(3).String() != "192.0.2.7" {
		t.Fatal("expected every address from 192.0.2.4 through 192.0.2.7")
	}
}

func TestColoFromEdgeHeaders(t *testing.T) {
	for _, test := range []struct{ name, value, want string }{
		{"Cf-Ray", "ABC123-hkg", "HKG"},
		{"X-Amz-Cf-Pop", "SIN52-P1", "SIN"},
		{"X-Served-By", "cache-a-FRA, cache-b-HHR", "HHR"},
		{"X-Id-Fe", "fr5-hw-edge-gc17", "FR"},
		{"Server", "BunnyCDN-TW1-1121", "TW"},
	} {
		header := http.Header{}
		header.Set(test.name, test.value)
		if got := getHeaderColo(header); got != test.want {
			t.Errorf("%s returned %q, want %q", test.name, got, test.want)
		}
	}
}
