create table gineco_privado.edicion_consulta (
    id uuid primary key references gineco_privado.derivacion(id) on delete cascade,
    llave uuid not null,
    medico text not null check (length(medico) between 1 and 300),
    desde timestamptz not null,
    vence timestamptz not null
);
alter table gineco_privado.edicion_consulta enable row level security;
revoke all on gineco_privado.edicion_consulta from public, anon, authenticated;
grant select, insert, update, delete on gineco_privado.edicion_consulta to anon;
create policy consulta_gesiona_edicion on gineco_privado.edicion_consulta for all to anon
    using ((select gineco_privado.funcion_estacion()) = 'consulta')
    with check ((select gineco_privado.funcion_estacion()) = 'consulta');

create function public.reservar_edicion_consulta(id_derivacion uuid, llave_edicion uuid, nombre_medico text)
returns jsonb language plpgsql security invoker set search_path = '' as $$
declare
    ahora timestamptz := statement_timestamp();
    propia boolean;
begin
    if gineco_privado.funcion_estacion() is distinct from 'consulta' then raise insufficient_privilege; end if;
    if id_derivacion is null or llave_edicion is null or coalesce(length(btrim(nombre_medico)),0) not between 1 and 300 then
        raise invalid_parameter_value;
    end if;
    insert into gineco_privado.edicion_consulta as e (id,llave,medico,desde,vence)
    values (id_derivacion,llave_edicion,btrim(nombre_medico),ahora,ahora+interval '2 minutes')
    on conflict(id) do update set llave=excluded.llave,medico=excluded.medico,
        desde=case when e.llave=excluded.llave then e.desde else excluded.desde end, vence=excluded.vence
    where e.llave=excluded.llave or e.vence<=ahora;
    propia := found;
    return (
        select jsonb_build_object('propia',propia,'medico',e.medico,'desde',e.desde)
        from gineco_privado.edicion_consulta e where e.id=id_derivacion
    );
end $$;

create function public.liberar_edicion_consulta(id_derivacion uuid, llave_edicion uuid)
returns void language plpgsql security invoker set search_path = '' as $$
begin
    if gineco_privado.funcion_estacion() is distinct from 'consulta' then raise insufficient_privilege; end if;
    delete from gineco_privado.edicion_consulta where id=id_derivacion and llave=llave_edicion;
end $$;

revoke all on function public.reservar_edicion_consulta(uuid,uuid,text), public.liberar_edicion_consulta(uuid,uuid)
    from public, authenticated;
grant execute on function public.reservar_edicion_consulta(uuid,uuid,text), public.liberar_edicion_consulta(uuid,uuid) to anon;

alter table gineco_privado.evento_consulta add column nss text check (length(nss) <= 80);
grant insert(nss) on gineco_privado.evento_consulta to anon;

create or replace function public.registrar_cambios_consulta(cambios jsonb)
returns void language plpgsql security invoker set search_path = '' as $$
declare fila record;
begin
    if gineco_privado.funcion_estacion() is distinct from 'consulta' then raise insufficient_privilege; end if;
    if jsonb_typeof(cambios) is distinct from 'array' or jsonb_array_length(cambios) > 100 then raise invalid_parameter_value; end if;
    perform pg_advisory_xact_lock(287647157102501);
    for fila in select * from jsonb_to_recordset(cambios)
        as dato(evento uuid, id uuid, nombre text, cedula text, estado smallint, nss text)
    loop
        insert into gineco_privado.evento_consulta(evento,id,nombre,cedula,estado,nss)
        values (fila.evento,fila.id,fila.nombre,fila.cedula,fila.estado,fila.nss)
        on conflict (evento) do nothing;
    end loop;
end $$;

create function public.leer_cambios_consulta_con_nss(desde bigint)
returns table(orden bigint, evento uuid, id uuid, visita bigint, llegada timestamp, nombre text, cedula text, estado smallint, nss text)
language plpgsql stable security invoker set search_path = '' as $$
begin
    if gineco_privado.funcion_estacion() is distinct from 'consulta' then raise insufficient_privilege; end if;
    return query select e.orden,e.evento,e.id,d.visita,d.llegada,e.nombre,e.cedula,e.estado,
        coalesce(e.nss, previo.nss, d.campos->>'nss', '')
    from gineco_privado.evento_consulta e
    join gineco_privado.derivacion d on d.id=e.id
    left join lateral (select anterior.nss from gineco_privado.evento_consulta anterior
        where anterior.id=e.id and anterior.orden<e.orden and anterior.nss is not null
        order by anterior.orden desc limit 1) previo on e.nss is null
    where e.orden > desde order by e.orden limit 100;
end $$;

revoke all on function public.leer_cambios_consulta_con_nss(bigint) from public, authenticated;
grant execute on function public.leer_cambios_consulta_con_nss(bigint) to anon;
