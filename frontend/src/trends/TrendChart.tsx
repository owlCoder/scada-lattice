import { useEffect, useMemo, useRef } from 'react'
import { LineChart, ScatterChart } from 'echarts/charts'
import { AxisPointerComponent, DataZoomComponent, GridComponent, TitleComponent, TooltipComponent } from 'echarts/components'
import { init, use as registerParts } from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { buildPanels, nearestPoint, splitLine, stateLabels, type ChartPanel, type ChartPoint, type PointState } from './chartData'
import type { TagHistoryResponse } from './types'

registerParts([LineChart, ScatterChart, AxisPointerComponent, DataZoomComponent, GridComponent, TitleComponent, TooltipComponent, CanvasRenderer])

const panelHeight = 150
const panelGap = 56
const topSpace = 34
const zoomSpace = 78

const utc = new Intl.DateTimeFormat('en-GB', {
  day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23', timeZone: 'UTC',
})

const markers: Record<Exclude<PointState, 'GOOD'>, { symbol: string; size: number; color: string; hollow?: boolean }> = {
  UNCERTAIN: { symbol: 'diamond', size: 8, color: '--trend-uncertain' },
  STALE: { symbol: 'circle', size: 7, color: '--trend-stale', hollow: true },
  BAD: { symbol: 'triangle', size: 9, color: '--trend-bad' },
  MIXED: { symbol: 'circle', size: 8, color: '--trend-stale', hollow: true },
}

type TrendChartProps = { result: TagHistoryResponse; sourceName: string }

export default function TrendChart({ result, sourceName }: TrendChartProps) {
  const container = useRef<HTMLDivElement>(null)
  const panels = useMemo(() => buildPanels(result), [result])
  const height = topSpace + panels.length * panelHeight + (panels.length - 1) * panelGap + zoomSpace

  useEffect(() => {
    const element = container.current
    if (!element || panels.length === 0) return
    const chart = init(element)
    const draw = () => chart.setOption(chartOption(panels, result, sourceName, element))
    draw()
    const resize = new ResizeObserver(() => chart.resize())
    resize.observe(element)
    const theme = new MutationObserver(draw)
    theme.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
    return () => {
      resize.disconnect()
      theme.disconnect()
      chart.dispose()
    }
  }, [panels, result, sourceName])

  if (panels.length === 0) return null

  const raw = result.aggregation === 'raw'
  const simulated = result.timeField === 'simulatedAt'
  return <section className="trends-chart" aria-label="Signal trends">
    <header>
      <div>
        <h2>{sourceName}</h2>
        <p>{simulated ? 'Simulation time in seconds' : 'Real time (UTC)'} · drag the bar below the chart to zoom</p>
      </div>
      <ul className="trends-legend" aria-label="Data quality">
        <li><i className="trends-key trends-key--good" />{raw ? 'Good' : 'No bad or stale data'}</li>
        {raw && <li><i className="trends-key trends-key--uncertain" />Uncertain</li>}
        {raw && <li><i className="trends-key trends-key--stale" />Stale</li>}
        {raw && <li><i className="trends-key trends-key--bad" />Bad</li>}
        {!raw && <li><i className="trends-key trends-key--stale" />Includes bad or stale</li>}
      </ul>
    </header>
    <div
      ref={container}
      style={{ height }}
      role="img"
      aria-label={`Trend of ${panels.map(panel => panel.tag.key).join(', ')} for ${sourceName}`}
    />
  </section>
}

function chartOption(panels: ChartPanel[], result: TagHistoryResponse, sourceName: string, element: HTMLElement) {
  const style = getComputedStyle(element)
  const color = (name: string) => style.getPropertyValue(name).trim()
  const simulated = result.timeField === 'simulatedAt'
  const all = panels.flatMap(panel => panel.points)
  const min = all.reduce((least, point) => Math.min(least, point.x), Infinity)
  const max = all.reduce((most, point) => Math.max(most, point.x), -Infinity)
  const top = (index: number) => topSpace + index * (panelHeight + panelGap)
  const axes = panels.map((_, index) => index)
  const label = { color: color('--muted'), fontSize: 11 }

  return {
    useUTC: true,
    animation: false,
    title: panels.map((panel, index) => ({
      text: panel.tag.key + (panel.unit ? ` (${panel.unit})` : ''),
      left: 8,
      top: top(index) - 30,
      textStyle: { color: color('--text'), fontSize: 12, fontWeight: 600 },
    })),
    grid: axes.map(index => ({ left: 56, right: 20, top: top(index), height: panelHeight })),
    xAxis: axes.map(index => ({
      type: simulated ? 'value' : 'time',
      gridIndex: index,
      ...(min < max ? { min, max } : {}),
      axisLine: { onZero: false, lineStyle: { color: color('--border-bright') } },
      axisTick: { show: false },
      axisLabel: { ...label, hideOverlap: true, ...(simulated ? { formatter: (value: number) => `${Math.round(value * 100) / 100} s` } : {}) },
      splitLine: { show: false },
    })),
    yAxis: [
      ...panels.map((panel, index) => {
        const onOff = panel.tag.dataType === 'boolean'
        return {
          type: 'value',
          gridIndex: index,
          scale: true,
          ...(onOff ? { min: 0, max: 1, interval: 1 } : { splitNumber: 3 }),
          axisLabel: onOff ? { ...label, formatter: (value: number) => value ? 'On' : 'Off' } : label,
          splitLine: { lineStyle: { color: color('--border') } },
        }
      }),
      ...axes.map(index => ({ type: 'value', gridIndex: index, min: 0, max: 1, show: false })),
    ],
    axisPointer: { link: [{ xAxisIndex: 'all' }], lineStyle: { color: color('--muted') }, label: { show: false } },
    dataZoom: [
      {
        type: 'slider', xAxisIndex: axes, bottom: 10, height: 20, left: 56, right: 20, showDetail: false, brushSelect: false,
        borderColor: color('--border'), fillerColor: color('--trend-zoom'), showDataShadow: false,
      },
    ],
    tooltip: {
      trigger: 'axis',
      confine: true,
      backgroundColor: color('--surface-2'),
      borderColor: color('--border-bright'),
      textStyle: { color: color('--text'), fontSize: 12 },
      formatter: (params: unknown) => {
        const first = (Array.isArray(params) ? params[0] : params) as { axisValue?: number | string } | undefined
        return first?.axisValue === undefined ? '' : tooltip(panels, Number(first.axisValue), result, sourceName)
      },
    },
    series: panels.flatMap((panel, index) => {
      const line = splitLine(panel)
      const shared = {
        type: 'line',
        xAxisIndex: index,
        yAxisIndex: index,
        showSymbol: false,
        connectNulls: false,
        step: panel.tag.dataType === 'boolean' ? 'end' : undefined,
        emphasis: { disabled: true },
      }
      const states = Object.keys(markers) as (keyof typeof markers)[]
      return [
        { ...shared, name: 'reliable', data: line.reliable, lineStyle: { width: 2, color: color('--trend-line') }, itemStyle: { color: color('--trend-line') } },
        { ...shared, name: 'unreliable', data: line.unreliable, lineStyle: { width: 1.5, type: 'dashed', color: color('--trend-stale') }, itemStyle: { color: color('--trend-stale') } },
        { type: 'scatter', xAxisIndex: index, yAxisIndex: index, symbolSize: 8, data: line.isolated, itemStyle: { color: color('--trend-line') } },
        ...states.flatMap(state => {
          const { symbol, size, color: name, hollow } = markers[state]
          const points = panel.points.filter(point => point.state === state)
          const marker = {
            type: 'scatter',
            xAxisIndex: index,
            symbol,
            symbolSize: size,
            itemStyle: hollow
              ? { color: color('--surface'), borderColor: color(name), borderWidth: 1.5 }
              : { color: color(name), borderColor: color('--surface'), borderWidth: 1 },
            emphasis: { disabled: true },
          }
          return [
            { ...marker, yAxisIndex: index, data: points.filter(point => point.value !== null).map(point => [point.x, point.value]) },
            { ...marker, yAxisIndex: panels.length + index, data: points.filter(point => point.value === null).map(point => [point.x, 0.04]) },
          ]
        }),
      ]
    }),
  }
}

function tooltip(panels: ChartPanel[], x: number, result: TagHistoryResponse, sourceName: string) {
  const root = document.createElement('div')
  root.className = 'trends-tooltip'
  const points = panels.map(panel => nearestPoint(panel, x))
  const shown = points.find(Boolean)
  add(root, 'strong', shown ? timeText(shown, result) : 'No data at this time')
  panels.forEach((panel, index) => {
    const point = points[index]
    const row = add(root, 'div', '')
    add(row, 'span', panel.tag.key)
    add(row, 'b', point ? valueText(panel, point) : 'No data')
    add(row, 'small', point ? stateText(point) : '')
  })
  add(root, 'small', `Source: ${sourceName} (${shown?.sourceKind ?? panels[0].tag.sourceKind})`)
  return root
}

function add(parent: HTMLElement, tag: string, text: string) {
  const node = document.createElement(tag)
  node.textContent = text
  parent.append(node)
  return node
}

function timeText(point: ChartPoint, result: TagHistoryResponse) {
  const real = point.utcTime ? `${utc.format(new Date(point.utcTime))} UTC` : undefined
  const simulation = point.simulatedSeconds === null ? undefined : `t = ${point.simulatedSeconds} s`
  const times = result.timeField === 'simulatedAt' ? [simulation, real] : [real, simulation]
  return times.filter(Boolean).join(' · ')
}

function stateText(point: ChartPoint) {
  if (point.sampleCount === undefined) return stateLabels[point.state]
  return `${point.state === 'GOOD' ? 'No bad or stale data' : stateLabels[point.state]} · ${point.sampleCount} readings`
}

function valueText(panel: ChartPanel, point: ChartPoint) {
  if (point.value === null) return 'No value'
  if (panel.tag.dataType === 'boolean') return point.value ? 'On' : 'Off'
  return point.value.toLocaleString('en-GB', { maximumFractionDigits: 2 }) + (panel.unit ? ` ${panel.unit}` : '')
}
