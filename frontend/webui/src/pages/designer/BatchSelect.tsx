import type { FC } from "react";
import { Button, Dropdown, Select } from "antd";
import { MoreOutlined } from "@ant-design/icons";
import type { ReferenceBatchSummary } from "@/api/offers/referenceApi";
import LightSurface from "@/pages/outfits/components/LightSurface";
import { useBatchRemoval } from "./useBatchRemoval";

type Props = {
  batches: ReferenceBatchSummary[];
  value: string | undefined;
  loading?: boolean;
  // undefined: вибір знято (порожнє значення), тоді можна створити нову партію
  onChange: (batchId: string | undefined) => void;
};

type BatchOption = { value: string; label: string; batch: ReferenceBatchSummary };

/** Вибір партії; хрестик знімає вибір. Кожен рядок має меню «⋯» з видаленням (правила видалення: useBatchRemoval). */
const BatchSelect: FC<Props> = ({ batches, value, loading, onChange }) => {
  const { requestDelete, modalHolder } = useBatchRemoval();

  return (
    <LightSurface>
      {modalHolder}
      <Select<string, BatchOption>
        style={{ minWidth: 260 }}
        loading={loading}
        placeholder="Оберіть партію"
        allowClear
        value={value}
        onChange={onChange}
        options={batches.map((b) => ({ value: b.id, label: b.name, batch: b }))}
        optionRender={(option) => (
          <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: 8 }}>
            <span style={{ overflow: "hidden", textOverflow: "ellipsis" }}>{option.data.label}</span>
            {/* Обгортка гасить кліки й від порталу меню, інакше вибір рядка спрацював би разом з пунктом меню */}
            <span onClick={(e) => e.stopPropagation()} onMouseDown={(e) => e.stopPropagation()}>
              <Dropdown
                trigger={["click"]}
                placement="bottomRight"
                menu={{
                  items: [{ key: "delete", label: "Видалити партію", danger: true }],
                  onClick: () => requestDelete(option.data.batch),
                }}
              >
                <Button type="text" size="small" aria-label={`Дії з партією ${option.data.label}`} icon={<MoreOutlined />} />
              </Dropdown>
            </span>
          </div>
        )}
      />
    </LightSurface>
  );
};

export default BatchSelect;
