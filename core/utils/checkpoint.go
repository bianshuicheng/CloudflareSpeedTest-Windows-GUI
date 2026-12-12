package utils

import (
	"encoding/csv"
	"log"
	"os"
	"strconv"
)

const (
	NotTested   = "未测试"
	Completed   = "已完成"
	Failed      = "测速失败"
	Interrupted = "已中断"
)

var (
	GUI              bool
	checkpointFile   *os.File
	checkpointWriter *csv.Writer
)

func csvHeader() []string {
	header := []string{"IP 地址", "已发送", "已接收", "丢包率", "平均延迟", "下载速度(MB/s)", "地区码"}
	if GUI {
		header = append(header, "下载状态")
	}
	return header
}

func (row *CloudflareIPData) csvFields() []string {
	fields := row.toString()
	if GUI {
		fields = append(fields, row.DownloadStatus)
	}
	return fields
}

// Each latency measurement has a unique sequence number, even for duplicate
// addresses. A later download record supersedes the earlier latency-only row.
func OpenCheckpoint() error {
	if noOutput() {
		return nil
	}
	var err error
	checkpointFile, err = os.Create(Output + ".checkpoint")
	if err != nil {
		return err
	}
	checkpointWriter = csv.NewWriter(checkpointFile)
	if err = checkpointWriter.Write(append(csvHeader(), "序号")); err != nil {
		return err
	}
	checkpointWriter.Flush()
	return checkpointWriter.Error()
}

// Latency workers call this inside the result lock. Download tests are serial.
func (row *CloudflareIPData) Checkpoint() {
	if checkpointWriter == nil {
		return
	}
	if row.Delay < InputMinDelay || row.Delay > InputMaxDelay || row.getLossRate() > InputMaxLossRate {
		return
	}
	if err := checkpointWriter.Write(append(row.csvFields(), strconv.Itoa(row.Sequence))); err != nil {
		log.Fatal("记录已完成的测速结果失败：", err)
	}
	checkpointWriter.Flush()
	if err := checkpointWriter.Error(); err != nil {
		log.Fatal("记录已完成的测速结果失败：", err)
	}
}

func CloseCheckpoint() {
	if checkpointFile != nil {
		if err := checkpointFile.Close(); err != nil {
			log.Fatal("关闭中断记录失败：", err)
		}
		checkpointWriter = nil
		checkpointFile = nil
	}
}
