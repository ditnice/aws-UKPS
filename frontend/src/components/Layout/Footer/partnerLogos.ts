export type PartnerLogo = {
  src: string
  alt: string
  width: number
  height: number
  // Height in px when the row has room for every logo at full size. Logos have very different
  // proportions, so each gets its own height to balance visually.
  maxHeight: number
}

export const providerLogo: Omit<PartnerLogo, 'maxHeight'> = {
  src: '/assets/footer/nice.svg',
  alt: 'National Institute for Health and Care Excellence',
  width: 90,
  height: 73,
}

export const partnerLogos: PartnerLogo[] = [
  {
    src: '/assets/footer/abpi.png',
    alt: 'Association of the British Pharmaceutical Industry',
    width: 600,
    height: 362,
    maxHeight: 62,
  },
  {
    src: '/assets/footer/dhsc.svg',
    alt: 'Department of Health and Social Care',
    width: 119,
    height: 101,
    maxHeight: 94,
  },
  {
    src: '/assets/footer/doh-ni.png',
    alt: 'Department of Health Northern Ireland',
    width: 600,
    height: 226,
    maxHeight: 40,
  },
  {
    src: '/assets/footer/medicines-uk.png',
    alt: 'Medicines UK',
    width: 800,
    height: 140,
    maxHeight: 40,
  },
  {
    src: '/assets/footer/scottish-government.png',
    alt: 'Scottish Government',
    width: 800,
    height: 155,
    maxHeight: 40,
  },
  {
    src: '/assets/footer/welsh-government.png',
    alt: 'Welsh Government',
    width: 239,
    height: 228,
    maxHeight: 94,
  },
]

// Combined width of the logos at full size, so CSS can scale them all down together when the row
// is narrower than this.
export const partnerRowWidth = partnerLogos.reduce(
  (total, { width, height, maxHeight }) => total + (maxHeight * width) / height,
  0,
)
