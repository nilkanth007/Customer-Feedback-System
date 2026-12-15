import { ChartOptions } from 'chart.js';

/**
 * Chart colors validated for color-vision deficiency and contrast in both modes
 * (blue / red poles of a diverging pair with a neutral gray midpoint for sentiment;
 * a single blue for single-series magnitude charts).
 */
export interface ChartTheme {
  primary: string;
  positive: string;
  neutral: string;
  negative: string;
  surface: string;
  ink: string;
  secondaryInk: string;
  grid: string;
  axis: string;
}

const LIGHT: ChartTheme = {
  primary: '#257de0',
  positive: '#257de0',
  neutral: '#a8a8a8',
  negative: '#ec4647',
  surface: '#ffffff',
  ink: '#191919',
  secondaryInk: '#666666',
  grid: '#e7e7e7',
  axis: '#c2c2c2',
};

const DARK: ChartTheme = {
  primary: '#338ced',
  positive: '#338ced',
  neutral: '#6e6e6e',
  negative: '#eb6263',
  surface: '#191919',
  ink: '#efefef',
  secondaryInk: '#9c9c9c',
  grid: '#303030',
  axis: '#474747',
};

export function chartTheme(): ChartTheme {
  return typeof matchMedia === 'function' && matchMedia('(prefers-color-scheme: dark)').matches ? DARK : LIGHT;
}

/** Shared anatomy: recessive grid, no vertical gridlines, secondary-ink ticks, hover tooltips. */
export function baseOptions(theme: ChartTheme, opts: { horizontal?: boolean; stacked?: boolean; yMax?: number; legend?: boolean } = {}): ChartOptions {
  const valueAxis = {
    beginAtZero: true,
    max: opts.yMax,
    stacked: opts.stacked,
    grid: { color: theme.grid },
    border: { display: false },
    ticks: { color: theme.secondaryInk, precision: 0 },
  };
  const categoryAxis = {
    stacked: opts.stacked,
    grid: { display: false },
    border: { color: theme.axis },
    ticks: { color: theme.secondaryInk, maxRotation: 0, autoSkipPadding: 12 },
  };

  return {
    responsive: true,
    maintainAspectRatio: false,
    animation: false,
    indexAxis: opts.horizontal ? 'y' : 'x',
    interaction: { mode: 'index', intersect: false },
    plugins: {
      legend: {
        display: opts.legend ?? false,
        position: 'top',
        align: 'start',
        labels: { color: theme.secondaryInk, usePointStyle: true, pointStyle: 'rectRounded', boxWidth: 10, boxHeight: 10 },
      },
      tooltip: {
        backgroundColor: theme.surface,
        titleColor: theme.ink,
        bodyColor: theme.ink,
        borderColor: theme.axis,
        borderWidth: 1,
        padding: 10,
        usePointStyle: true,
      },
    },
    scales: opts.horizontal ? { x: valueAxis, y: categoryAxis } : { x: categoryAxis, y: valueAxis },
  } as ChartOptions;
}
