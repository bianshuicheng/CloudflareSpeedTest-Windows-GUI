package utils

import (
	"fmt"
	"os"
	"strings"
	"time"

	"github.com/cheggaaa/pb/v3"
)

type Bar struct {
	pb         *pb.ProgressBar
	total      int
	current    int
	prefix     string
	detail     string
	lastUpdate time.Time
	lastCount  int
}

func NewBar(count int, MyStrStart, MyStrEnd string) *Bar {
	if GUI {
		return &Bar{total: count, prefix: strings.TrimSpace(MyStrStart)}
	}
	tmpl := fmt.Sprintf(`{{counters . }} {{ bar . "[" "-" (cycle . "↖" "↗" "↘" "↙" ) "_" "]"}} %s {{string . "MyStr" | green}} %s `, MyStrStart, MyStrEnd)
	bar := pb.ProgressBarTemplate(tmpl).Start(count)
	return &Bar{pb: bar}
}

func (b *Bar) Grow(num int, MyStrVal string) {
	if b.pb == nil {
		b.current += num
		b.detail = MyStrVal
		if time.Since(b.lastUpdate) >= 100*time.Millisecond {
			b.report()
		}
		return
	}
	b.pb.Set("MyStr", MyStrVal).Add(num)
}

func (b *Bar) Done() {
	if b.pb == nil {
		if b.current != b.lastCount {
			b.report()
		}
		return
	}
	b.pb.Finish()
}

func (b *Bar) report() {
	fmt.Fprintf(os.Stderr, "%d / %d [测速] %s %s\n", b.current, b.total, b.prefix, b.detail)
	b.lastUpdate = time.Now()
	b.lastCount = b.current
}
