export type PartnerLogo = {
  src: string
  alt: string
  width: number
  height: number
  // Logos have very different proportions, so each is sized to balance visually in the row.
  size: 'small' | 'medium' | 'large'
}

export const providerLogo: Omit<PartnerLogo, 'size'> = {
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
    size: 'medium',
  },
  {
    src: '/assets/footer/dhsc.svg',
    alt: 'Department of Health and Social Care',
    width: 119,
    height: 101,
    size: 'large',
  },
  {
    src: '/assets/footer/doh-ni.png',
    alt: 'Department of Health Northern Ireland',
    width: 600,
    height: 226,
    size: 'small',
  },
  {
    src: '/assets/footer/medicines-uk.png',
    alt: 'Medicines UK',
    width: 800,
    height: 140,
    size: 'small',
  },
  {
    src: '/assets/footer/scottish-government.png',
    alt: 'Scottish Government',
    width: 800,
    height: 155,
    size: 'small',
  },
  {
    src: '/assets/footer/welsh-government.png',
    alt: 'Welsh Government',
    width: 239,
    height: 228,
    size: 'large',
  },
]
