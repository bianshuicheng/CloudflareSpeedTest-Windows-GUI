package task

import (
	"bufio"
	"context"
	"encoding/binary"
	"log"
	"math/rand"
	"net"
	"net/netip"
	"os"
	"strings"
	"time"
)

const defaultInputFile = "ip.txt"

var (
	TestAll bool
	IPFile  = defaultInputFile
	IPText  string
)

func InitRandSeed() {
	rand.Seed(time.Now().UnixNano())
}

func isIPv4(ip string) bool {
	return strings.Contains(ip, ".")
}

// Expand addresses as workers become available. An interrupt during a large
// IPv4 -allip run should not wait for the whole range to be allocated.
type ipRange struct {
	prefix netip.Prefix
	count  int
	stride int
}

func parseRange(text string) (ipRange, error) {
	var prefix netip.Prefix
	if strings.Contains(text, "/") {
		parsed, err := netip.ParsePrefix(text)
		if err != nil {
			return ipRange{}, err
		}
		prefix = parsed.Masked()
	} else {
		addr, err := netip.ParseAddr(text)
		if err != nil {
			return ipRange{}, err
		}
		prefix = netip.PrefixFrom(addr, addr.BitLen())
	}
	group := ipRange{prefix: prefix, count: 1, stride: 1}
	if prefix.Addr().Is4() {
		group.count = 1 << (32 - prefix.Bits())
		if !TestAll {
			// One random address per /24 or per narrower CIDR.
			group.stride = 256
			if group.count < group.stride {
				group.stride = group.count
			}
			group.count /= group.stride
		}
	} else if prefix.Bits() < 112 {
		// The original IPv6 sampler advances a random byte with a roughly
		// 50% chance of carrying. Use its expected sample count so even ::/0
		// terminates, and constrain every random bit to the given prefix.
		group.count = 1 << ((112 - prefix.Bits() + 7) / 8)
	}
	return group, nil
}

func (group ipRange) address(index int) *net.IPAddr {
	addr := group.prefix.Addr()
	if addr.Is4() {
		bytes := addr.As4()
		offset := index * group.stride
		if group.stride > 1 {
			offset += rand.Intn(group.stride)
		}
		binary.BigEndian.PutUint32(bytes[:], binary.BigEndian.Uint32(bytes[:])+uint32(offset))
		return &net.IPAddr{IP: net.IP(bytes[:])}
	}
	bytes := addr.As16()
	for i := group.prefix.Bits() / 8; i < len(bytes); i++ {
		hostBits := (i+1)*8 - group.prefix.Bits()
		if hostBits > 8 {
			hostBits = 8
		}
		bytes[i] |= byte(rand.Intn(1 << hostBits))
	}
	return &net.IPAddr{IP: net.IP(bytes[:])}
}

func loadIPRanges(ctx context.Context) ([]ipRange, int) {
	var scanner *bufio.Scanner
	if IPText != "" {
		scanner = bufio.NewScanner(strings.NewReader(strings.ReplaceAll(IPText, ",", "\n")))
	} else {
		if IPFile == "" {
			IPFile = defaultInputFile
		}
		file, err := os.Open(IPFile)
		if err != nil {
			log.Fatal(err)
		}
		defer file.Close()
		scanner = bufio.NewScanner(file)
	}
	var groups []ipRange
	total := 0
	for scanner.Scan() {
		if ctx.Err() != nil {
			return nil, 0
		}
		text := strings.TrimSpace(strings.TrimPrefix(scanner.Text(), "\uFEFF"))
		if text == "" {
			continue
		}
		group, err := parseRange(text)
		if err != nil {
			log.Fatalln("ParseCIDR err", err)
		}
		groups = append(groups, group)
		total += group.count
	}
	if err := scanner.Err(); err != nil {
		log.Fatal("读取 IP 列表失败：", err)
	}
	return groups, total
}
