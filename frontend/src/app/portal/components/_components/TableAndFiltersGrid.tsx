import { Grid, GridItem } from '@nice-digital/nds-grid'

import styles from './TableAndFiltersGrid.module.scss'

export type TableAndFiltersGridProps = {
  title: string
  filters: React.ReactNode
  table: React.ReactNode
}
export const TableAndFiltersGrid = ({ title, filters, table }: TableAndFiltersGridProps) => {
  return (
    <>
      <h2>{title}</h2>
      <Grid gutter="loose">
        <GridItem
          cols={12}
          md={4}
          lg={3}
          className={styles.filters}
          elementType="section"
          aria-label="Filter results"
        >
          {filters}
        </GridItem>
        <GridItem
          cols={12}
          md={8}
          lg={9}
          className={styles.table}
          elementType="section"
          aria-labelledby="filter-summary"
        >
          {table}
        </GridItem>
      </Grid>
    </>
  )
}
