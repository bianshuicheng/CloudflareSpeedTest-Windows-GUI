package task

import (
	"context"
	"fmt"
	"net"
	"sort"
	"strconv"
	"sync"
	"time"

	"github.com/XIU2/CloudflareSpeedTest/utils"
)

const (
	tcpConnectTimeout = time.Second * 1
	maxRoutine        = 1000
	defaultRoutines   = 200
	defaultPort       = 443
	defaultPingTimes  = 4
)

var (
	Routines      = defaultRoutines
	TCPPort   int = defaultPort
	PingTimes int = defaultPingTimes
)

type Ping struct {
	ctx     context.Context
	wg      *sync.WaitGroup
	m       *sync.Mutex
	ranges  []ipRange
	csv     utils.PingDelaySet
	control chan bool
	bar     *utils.Bar
}

func checkPingDefault() {
	if Routines <= 0 {
		Routines = defaultRoutines
	}
	if TCPPort <= 0 || TCPPort >= 65535 {
		TCPPort = defaultPort
	}
	if PingTimes <= 0 {
		PingTimes = defaultPingTimes
	}
}

func NewPing(ctx context.Context) *Ping {
	checkPingDefault()
	ranges, total := loadIPRanges(ctx)
	return &Ping{
		ctx:     ctx,
		wg:      &sync.WaitGroup{},
		m:       &sync.Mutex{},
		ranges:  ranges,
		csv:     make(utils.PingDelaySet, 0),
		control: make(chan bool, Routines),
		bar:     utils.NewBar(total, "可用:", ""),
	}
}

func (p *Ping) Run() utils.PingDelaySet {
	if len(p.ranges) == 0 {
		p.bar.Done()
		return p.csv
	}
	if Httping {
		utils.Cyan.Printf("开始延迟测速（模式：HTTP, 端口：%d, 范围：%v ~ %v ms, 丢包：%.2f)\n", TCPPort, utils.InputMinDelay.Milliseconds(), utils.InputMaxDelay.Milliseconds(), utils.InputMaxLossRate)
	} else {
		utils.Cyan.Printf("开始延迟测速（模式：TCP, 端口：%d, 范围：%v ~ %v ms, 丢包：%.2f)\n", TCPPort, utils.InputMinDelay.Milliseconds(), utils.InputMaxDelay.Milliseconds(), utils.InputMaxLossRate)
	}
dispatch:
	for _, group := range p.ranges {
		for i := 0; i < group.count; i++ {
			select {
			case <-p.ctx.Done():
				break dispatch
			case p.control <- false:
				p.wg.Add(1)
				go p.start(group.address(i))
			}
		}
	}
	p.wg.Wait()
	p.bar.Done()
	sort.Sort(p.csv)
	return p.csv
}

func (p *Ping) start(ip *net.IPAddr) {
	defer p.wg.Done()
	p.tcpingHandler(ip)
	<-p.control
}

// bool connectionSucceed float32 time
func (p *Ping) tcping(ip *net.IPAddr) (bool, time.Duration) {
	startTime := time.Now()
	var fullAddress string
	if isIPv4(ip.String()) {
		fullAddress = fmt.Sprintf("%s:%d", ip.String(), TCPPort)
	} else {
		fullAddress = fmt.Sprintf("[%s]:%d", ip.String(), TCPPort)
	}
	dialer := net.Dialer{Timeout: tcpConnectTimeout}
	conn, err := dialer.DialContext(p.ctx, "tcp", fullAddress)
	if err != nil {
		return false, 0
	}
	defer conn.Close()
	duration := time.Since(startTime)
	return true, duration
}

// pingReceived pingTotalTime
func (p *Ping) checkConnection(ip *net.IPAddr) (recv int, totalDelay time.Duration, colo string) {
	if Httping {
		recv, totalDelay, colo = p.httping(ip)
		return
	}
	colo = "" // TCPing 不获取 colo
	for i := 0; i < PingTimes; i++ {
		if p.ctx.Err() != nil {
			return 0, 0, ""
		}
		if ok, delay := p.tcping(ip); ok {
			recv++
			totalDelay += delay
		} else if p.ctx.Err() != nil {
			// An unfinished address is not evidence of packet loss.
			return 0, 0, ""
		}
	}
	return
}

// handle tcping
func (p *Ping) tcpingHandler(ip *net.IPAddr) {
	recv, totalDelay, colo := p.checkConnection(ip)
	p.m.Lock()
	defer p.m.Unlock()
	if recv != 0 {
		row := utils.CloudflareIPData{
			PingData: &utils.PingData{
				IP: ip, Sended: PingTimes, Received: recv,
				Delay: totalDelay / time.Duration(recv), Colo: colo,
			},
			DownloadStatus: utils.NotTested,
			Sequence:       len(p.csv) + 1,
		}
		row.Checkpoint()
		p.csv = append(p.csv, row)
	} else if p.ctx.Err() != nil {
		return
	}
	p.bar.Grow(1, strconv.Itoa(len(p.csv)))
}
