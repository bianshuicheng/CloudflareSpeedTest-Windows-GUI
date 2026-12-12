package utils

import (
	"sort"
	"testing"
	"time"
)

func TestDelayFilterChecksEveryLossGroup(t *testing.T) {
	old := InputMaxDelay
	defer func() { InputMaxDelay = old }()
	InputMaxDelay = 100 * time.Millisecond
	rows := PingDelaySet{
		{PingData: &PingData{Sended: 4, Received: 3, Delay: 60 * time.Millisecond}},
		{PingData: &PingData{Sended: 4, Received: 4, Delay: 120 * time.Millisecond}},
	}
	sort.Sort(rows)
	got := rows.FilterDelay()
	if len(got) != 1 || got[0].Received != 3 {
		t.Fatal("an over-limit address must not hide a faster IP in the next packet-loss group")
	}
}
