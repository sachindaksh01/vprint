import { loadDefaultMarks, type Mark } from './marks'

/** Everything that describes one imposition job except the file (what presets store). */
export interface Args {
  cutStack: boolean
  vdp: boolean
  pdf: boolean
  editor: boolean
  check: boolean
  diecut: boolean
  curves: boolean
  estimate: boolean
  plate: boolean
  dutch: boolean
  gangBackRotate: boolean
  sidebind: boolean
  sbDuplex: boolean
  sbEdge: string
  sbStripMm: number
  sbFill: string
  sbColor: string
  sbPinMarks: boolean
  sbPins: number
  sbPinInsetMm: number
  gang: boolean
  gangQty: number[]
  gangAuto: boolean
  booklet: boolean
  bookletUp: number
  perfectBound: boolean
  sheetsPerSignature: number
  evenSignatures: boolean
  collatingMarks: boolean
  bookletPrintAs: number
  rightToLeft: boolean
  blanksInMiddle: boolean
  creepMode: number
  creepMm: number
  creepTotalMm: number
  bookPageMode: number
  bookPageWMm: number
  bookPageHMm: number
  bookKeepRatio: boolean
  cutFlow: string
  cutRightToLeft: boolean
  cutBottomToTop: boolean
  sheetWidthMm: number
  sheetHeightMm: number
  landscape: boolean
  rows: number
  columns: number
  gapMm: number
  gapYMm: number | null
  marginMm: number
  sideMargins: boolean
  marginTopMm: number
  marginBottomMm: number
  marginLeftMm: number
  marginRightMm: number
  rotatePages: boolean
  copies: number
  duplex: boolean
  tumbleBack: boolean
  sheetOrder: number
  placement: number
  blockTurn: number
  gapList: string
  flipRule: string
  shuffleRule: string
  layoutCopiesX: number
  layoutCopiesY: number
  pressXMm: number
  pressYMm: number
  pressRotDeg: number
  pressTarget: number
  marks: Mark[]
  jobName: string
  jobDate: string
  jobTime: string
  resizeMm: [number, number] | null
  dieMarks: boolean
}

export const DEFAULTS: Args = {
  cutStack: false,
  vdp: false,
  pdf: false,
  editor: false,
  check: false,
  diecut: false,
  curves: false,
  estimate: false,
  plate: false,
  dutch: false,
  gangBackRotate: false,
  sidebind: false,
  sbDuplex: false,
  sbEdge: 'left',
  sbStripMm: 10,
  sbFill: 'match',
  sbColor: '',
  sbPinMarks: false,
  sbPins: 2,
  sbPinInsetMm: 5,
  gang: false,
  gangQty: [],
  gangAuto: false,
  booklet: false,
  bookletUp: 2,
  perfectBound: false,
  sheetsPerSignature: 1,
  evenSignatures: true,
  collatingMarks: true,
  bookletPrintAs: 0,
  rightToLeft: false,
  blanksInMiddle: false,
  creepMode: 0,
  creepMm: 0,
  creepTotalMm: 0,
  bookPageMode: 0,
  bookPageWMm: 0,
  bookPageHMm: 0,
  bookKeepRatio: true,
  cutFlow: 'DRW',
  cutRightToLeft: false,
  cutBottomToTop: false,
  sheetWidthMm: 330.2,
  sheetHeightMm: 482.6,
  landscape: false,
  rows: 1,
  columns: 1,
  gapMm: 0,
  gapYMm: null,
  marginMm: 0,
  sideMargins: false,
  marginTopMm: 0,
  marginBottomMm: 0,
  marginLeftMm: 0,
  marginRightMm: 0,
  rotatePages: false,
  copies: 1,
  duplex: false,
  tumbleBack: false,
  sheetOrder: 0,
  placement: 0,
  blockTurn: 0,
  gapList: '',
  flipRule: '',
  shuffleRule: '',
  layoutCopiesX: 1,
  layoutCopiesY: 1,
  pressXMm: 0,
  pressYMm: 0,
  pressRotDeg: 0,
  pressTarget: 0,
  marks: loadDefaultMarks(),
  jobName: '',
  jobDate: new Date().toLocaleDateString('en-CA'),
  jobTime: new Date().toTimeString().slice(0, 5),
  resizeMm: null,
  dieMarks: false,
}

/** What `nup_summary` answers for a file and these settings. */
export interface Summary {
  sheetCount: number
  perSheet: number
  percentUsed: number | null
  sheetWidthPt: number
  sheetHeightPt: number
  error: string | null
  booklet: { padded: number; blanks: number; physical: number; signatures: number; sigSheets: number; perSheet: number; folds: string; plates: number } | null
  bookletWarning: string | null
  bookFitMm: [number, number] | null
  bookFitTurnedMm: [number, number] | null
  dutchCapacity: number | null
  gang: { placed: number; wanted: number; counts: [number, number][]; runLength: number; percentUsed: number } | null
}
